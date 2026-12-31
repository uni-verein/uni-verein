using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Models;
using UniVerein.Api.Models.Mail;
using UniVerein.Api.Tenancy;
using UniVerein.Api.Exceptions;
using UniVerein.Api.Helper;
using UniVerein.Api.Interfaces;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using MailKit;
using MailKit.Net.Smtp;
using Microsoft.EntityFrameworkCore;
using MailKit.Security;
using Microsoft.AspNetCore.SignalR;
using MimeKit;
using Serilog;
using SmtpClient = MailKit.Net.Smtp.SmtpClient;

namespace UniVerein.Api.Services;

public class MailService : ISystemMailSender
{
    // MailKit waits two minutes by default, which is too long for an admin who just typed a wrong host.
    private const int ConnectionCheckTimeoutMs = 15_000;

    private readonly TenantRepository _repo;
    private readonly CryptoService _crypto;
    private readonly IHubContext<EmailProgressHub> _hubContext;
    private readonly IImapClientWrapper _imapClient;
    private readonly HubConnectionTenants? _connectionTenants;

    public MailService(TenantRepository repo, CryptoService crypto, IHubContext<EmailProgressHub> hubContext,
        IImapClientWrapper? imapClient = null, HubConnectionTenants? connectionTenants = null)
    {
        _connectionTenants = connectionTenants;
        _repo = repo;
        _crypto = crypto;
        _hubContext = hubContext;
        _imapClient = imapClient ?? new ImapClientWrapper();
    }

    private async Task SendToClientAsync(string connectionId, string method, object? payload)
    {
        if (_connectionTenants != null && !_connectionTenants.IsAllowed(connectionId, _repo.CurrentTenantId))
        {
            Log.Warning("MailService: SendToClientAsync -> Connection belongs to another tenant, {Method} not sent.", method);
            return;
        }

        await _hubContext.Clients.Client(connectionId).SendAsync(method, payload);
    }

    public async Task SendTestMailAsync(string email)
    {
        MailSettingsEntity? mailSettings = await _repo.Query<MailSettingsEntity>()
            .FirstOrDefaultAsync(x => x.DeletedAt == null);

        if (mailSettings is not null)
            await EnsureSmtpConnectionAsync(mailSettings);

        EmailRequest request = new()
        {
            Subject = $"Test mail from {mailSettings?.FromMail ?? ""}",
            HtmlBody = "Email successfully configured"
        };

        SendSummaryResult summary =
            await SendEmailsAsync([new Recipient() { Email = email }], request, "123456789");

        if (summary.Failed > 0)
            throw new BaseHttpException(ApiErrorCodes.MAIL_SEND_FAILED, HttpStatusCode.UnprocessableEntity,
                errorMessage: "The test mail could not be sent.",
                moreInfo: summary.Results.FirstOrDefault(x => !x.Success)?.ErrorMessage);
    }

    public async Task SendEmailWithBccOnlyAsync(List<Recipient> bccRecipients, EmailRequest request,
        string connectionId)
    {
        MailSettingsEntity? mailSettings = await _repo.Query<MailSettingsEntity>().FirstOrDefaultAsync(x => x.DeletedAt == null);

        if (mailSettings is null)
            throw new NotFoundHttpException(errorCode: ApiErrorCodes.RESOURCE_NOT_FOUND,
                errorMessage: "Mail settings not found.",
                moreInfo: "No mail settings could be found.");

        List<PreparedAttachment> preparedAttachments = PrepareAttachments(request);

        MimeMessage message = BuildMessage(new Recipient()
        {
            Email = mailSettings.FromMail,
            FirstName = SenderDisplayName(mailSettings)
        }, request, mailSettings, preparedAttachments);

        foreach (Recipient bcc in bccRecipients)
            message.Bcc.Add(new MailboxAddress($"{bcc.FirstName} {bcc.LastName}", bcc.Email));

        await SendBccMessageAsync(message, mailSettings, connectionId);
    }

    private async Task SendBccMessageAsync(MimeMessage message, MailSettingsEntity settings, string connectionId)
    {
        using SmtpClient smtpClient = new SmtpClient();

        try
        {
            await ConnectSmtpClientAsync(smtpClient, settings);
            EmailResult result = await SendOnExistingConnectionAsync(smtpClient, message,
                new Recipient() { Email = settings.FromMail, FirstName = SenderDisplayName(settings), LastName = string.Empty });
            await BccProgressUpdate(message, connectionId, result.Success);
            Log.Information("MailService: SendBccMessageAsync -> Bcc mail to {Total} recipients finished, successful: {Success}.",
                message.Bcc.Count, result.Success);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SMTP connection failed for bcc mail");
            throw;
        }
        finally
        {
            await smtpClient.DisconnectAsync(true);
        }
    }

    private async Task BccProgressUpdate(MimeMessage message, string connectionId, bool success)
    {
        int totalCount = message.Bcc.Count;
        SendSummaryResult summary = new() { Total = totalCount };
        ProcessingState state = new();

        foreach (MailboxAddress address in message.Bcc.OfType<MailboxAddress>())
        {
            EmailResult result = new()
            {
                Email = address.Address,
                Success = success
            };

            (int currentProcessed, int successful, int failed) = state.RegisterResult(result);

            lock (summary)
            {
                summary.Results.Add(result);
                summary.Successful = successful;
                summary.Failed = failed;
            }

            await SendToClientAsync(connectionId, "ProgressUpdate", new
            {
                progress = (int)((double)currentProcessed / totalCount * 100),
                processed = currentProcessed,
                total = totalCount,
                successful,
                failed,
                lastResult = result
            });
        }

        await SendToClientAsync(connectionId, "SendComplete", summary);
    }

    public async Task<SendSummaryResult> SendEmailsAsync(List<Recipient> recipients, EmailRequest request,
        string connectionId)
    {
        SendSummaryResult summary = new() { Total = recipients.Count };
        MailSettingsEntity? mailSettings = await _repo.Query<MailSettingsEntity>().FirstOrDefaultAsync(x => x.DeletedAt == null);

        if (mailSettings is null)
            throw new NotFoundHttpException(errorCode: ApiErrorCodes.RESOURCE_NOT_FOUND,
                errorMessage: "Mail settings not found.",
                moreInfo: "No mail settings could be found.");

        List<PreparedAttachment> preparedAttachments = PrepareAttachments(request);

        const int connectionCount = 3;

        List<List<Recipient>> chunks = Enumerable.Range(0, connectionCount)
            .Select(i => recipients.Where((_, index) => index % connectionCount == i).ToList())
            .Where(chunk => chunk.Count > 0)
            .ToList();

        ProcessingState state = new();
        IEnumerable<Task> connectionTasks = chunks.Select(chunk =>
            ProcessChunkWithSingleConnectionAsync(
                chunk,
                request,
                mailSettings,
                preparedAttachments,
                summary,
                connectionId,
                state,
                recipients.Count
            )
        );

        MimeMessage message = BuildMessage(new Recipient()
        {
            Email = mailSettings.FromMail ?? string.Empty,
            FirstName = String.Join(", ", recipients.Select(x => x.Email).ToArray()),
            LastName = "",
        }, request, mailSettings, preparedAttachments);
        await CopyToSentFolderAsync(message, mailSettings);

        await Task.WhenAll(connectionTasks);
        await SendToClientAsync(connectionId, "SendComplete", summary);
        Log.Information("MailService: SendEmailsAsync -> Finished sending, total {Total}, successful {Successful}, failed {Failed}.",
            summary.Total, summary.Successful, summary.Failed);
        return summary;
    }

    public async Task<List<EmailResult>> SendBatchAsync(List<(Recipient Recipient, EmailRequest Request)> mails)
    {
        MailSettingsEntity? mailSettings = await _repo.Query<MailSettingsEntity>().FirstOrDefaultAsync(x => x.DeletedAt == null);

        if (mailSettings is null)
            throw new NotFoundHttpException(errorCode: ApiErrorCodes.RESOURCE_NOT_FOUND,
                errorMessage: "Mail settings not found.",
                moreInfo: "No mail settings could be found.");

        Dictionary<EmailRequest, List<PreparedAttachment>> attachmentsByRequest = new(ReferenceEqualityComparer.Instance);
        List<EmailResult> results = [];
        using SmtpClient client = new SmtpClient();

        try
        {
            for (int i = 0; i < mails.Count; i++)
            {
                (Recipient recipient, EmailRequest request) = mails[i];

                if (!client.IsConnected)
                    await ConnectSmtpClientAsync(client, mailSettings);

                if (!client.IsConnected)
                {
                    results.AddRange(mails.Skip(i).Select(m => new EmailResult
                    {
                        Email = m.Recipient.Email,
                        Success = false,
                        ErrorMessage = "SMTP connection failed."
                    }));
                    break;
                }

                if (!attachmentsByRequest.TryGetValue(request, out List<PreparedAttachment>? preparedAttachments))
                {
                    preparedAttachments = PrepareAttachments(request);
                    attachmentsByRequest[request] = preparedAttachments;
                }

                MimeMessage message = BuildMessage(recipient, request, mailSettings, preparedAttachments);
                results.Add(await SendOnExistingConnectionAsync(client, message, recipient));
            }
        }
        finally
        {
            if (client.IsConnected)
                await client.DisconnectAsync(true);
        }

        return results;
    }

    private async Task ProcessChunkWithSingleConnectionAsync(List<Recipient> chunk, EmailRequest request,
        MailSettingsEntity settings, List<PreparedAttachment> preparedAttachments,
        SendSummaryResult summary, string connectionId, ProcessingState state, int totalCount)
    {
        using SmtpClient client = new SmtpClient();

        try
        {
            await ConnectSmtpClientAsync(client, settings);

            foreach (Recipient recipient in chunk)
            {
                if (!client.IsConnected || !client.IsAuthenticated)
                {
                    Log.Warning("MailService: SMTP connection lost, reconnecting.");
                    await ConnectSmtpClientAsync(client, settings);
                }

                MimeMessage message = BuildMessage(recipient, request, settings, preparedAttachments);
                EmailResult result = await SendOnExistingConnectionAsync(client, message, recipient);
                (int currentProcessed, int successful, int failed) = state.RegisterResult(result);

                lock (summary)
                {
                    summary.Results.Add(result);
                    summary.Successful = successful;
                    summary.Failed = failed;
                }

                await SendToClientAsync(connectionId, "ProgressUpdate", new
                {
                    progress = (int)((double)currentProcessed / totalCount * 100),
                    processed = currentProcessed,
                    total = totalCount,
                    successful,
                    failed,
                    lastResult = result
                });
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SMTP connection failed for chunk");
            throw;
        }
        finally
        {
            if (client.IsConnected)
                await client.DisconnectAsync(true);
        }
    }

    private async Task<EmailResult> SendOnExistingConnectionAsync(SmtpClient client, MimeMessage message,
        Recipient recipient)
    {
        try
        {
            await client.SendAsync(message);

            return new EmailResult { Email = recipient.Email, Success = true };
        }
        catch (Exception ex)
        {
            Log.Error("MailService: Failed to send a mail, {ExceptionType}, SMTP status {SmtpStatusCode}.",
                ex.GetType().Name, (ex as SmtpCommandException)?.StatusCode.ToString() ?? "n/a");
            return new EmailResult
            {
                Email = recipient.Email,
                Success = false,
                ErrorMessage = ex.Message
            };
        }
    }

    private async Task CopyToSentFolderAsync(MimeMessage message, MailSettingsEntity settings)
    {
        if (string.IsNullOrWhiteSpace(settings.ImapServer))
            return;

        try
        {
            SecureSocketOptions option = MailTlsHelper.ResolveSocketOptions(settings.EnableSsl, settings.ImapPort,
                MailTlsHelper.ImapImplicitTlsPort);

            await _imapClient.ConnectAsync(settings.ImapServer, settings.ImapPort, option);
            await _imapClient.AuthenticateAsync(settings.Username, _crypto.Decrypt(settings.Password) ?? string.Empty);
            await _imapClient.AppendAsync("Sent", message);
            await _imapClient.DisconnectAsync();

            Log.Information("Copy mail to sent-folder");
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Error while copy mail to Sent-folder");
        }
    }

    private async Task ConnectSmtpClientAsync(SmtpClient client, MailSettingsEntity settings)
    {
        try
        {
            if (client.IsConnected)
                await client.DisconnectAsync(true);

            await client.ConnectAsync(settings.SmtpServer, settings.Port, SmtpSocketOptions(settings));

            if (client.Capabilities.Contains(SmtpCapability.Authentication) &&
                !string.IsNullOrWhiteSpace(settings.Username))
                await client.AuthenticateAsync(settings.Username, _crypto.Decrypt(settings.Password) ?? string.Empty);
        }
        catch (Exception ex)
        {
            if (MailTlsHelper.IsTlsUnavailable(ex))
                Log.Error(ex, "SMTP connection refused: the mail server does not offer a secure connection " +
                              "(port {Port}), the password was not sent.", settings.Port);
            else
                Log.Error(ex, "SMTP connection failed");
        }
    }

    private static SecureSocketOptions SmtpSocketOptions(MailSettingsEntity settings)
    {
        return MailTlsHelper.ResolveSocketOptions(settings.EnableSsl, settings.Port,
            MailTlsHelper.SmtpImplicitTlsPort);
    }

    private async Task EnsureSmtpConnectionAsync(MailSettingsEntity settings)
    {
        using SmtpClient client = new SmtpClient { Timeout = ConnectionCheckTimeoutMs };

        try
        {
            await client.ConnectAsync(settings.SmtpServer, settings.Port, SmtpSocketOptions(settings));

            if (client.Capabilities.Contains(SmtpCapability.Authentication) &&
                !string.IsNullOrWhiteSpace(settings.Username))
                await client.AuthenticateAsync(settings.Username, _crypto.Decrypt(settings.Password) ?? string.Empty);

            await client.DisconnectAsync(true);
        }
        catch (Exception ex) when (MailTlsHelper.IsTlsUnavailable(ex))
        {
            throw new BaseHttpException(ApiErrorCodes.MAIL_TLS_UNAVAILABLE, HttpStatusCode.UnprocessableEntity, ex,
                errorMessage: "The mail server does not offer a secure connection.",
                moreInfo: ex.Message);
        }
        catch (AuthenticationException ex)
        {
            throw new BaseHttpException(ApiErrorCodes.MAIL_AUTH_FAILED, HttpStatusCode.UnprocessableEntity, ex,
                errorMessage: "The mail server rejected the login.",
                moreInfo: ex.Message);
        }
        catch (Exception ex)
        {
            throw new BaseHttpException(ApiErrorCodes.MAIL_CONNECTION_FAILED, HttpStatusCode.UnprocessableEntity, ex,
                errorMessage: "The mail server could not be reached.",
                moreInfo: ex.Message);
        }
    }

    private static string SenderDisplayName(MailSettingsEntity settings)
    {
        return string.IsNullOrWhiteSpace(settings.FromName) ? settings.FromMail : settings.FromName;
    }

    private static List<PreparedAttachment> PrepareAttachments(EmailRequest request)
    {
        return request.Attachments.Select(att => new PreparedAttachment
        {
            FileName = att.FileName,
            ContentType = att.ContentType,
            ContentId = att.ContentId,
            IsInline = att.IsInline,
            Bytes = Convert.FromBase64String(att.Base64Content)
        }).ToList();
    }

    private static MimeMessage BuildMessage(Recipient recipient, EmailRequest request, MailSettingsEntity settings,
        List<PreparedAttachment> preparedAttachments)
    {
        MimeMessage message = new();
        message.From.Add(new MailboxAddress(SenderDisplayName(settings), settings.FromMail));
        message.To.Add(new MailboxAddress($"{recipient.FirstName} {recipient.LastName}", recipient.Email));
        message.Subject = request.Subject;

        BodyBuilder bodyBuilder = new()
        {
            HtmlBody = request.HtmlBody
                .Replace("{fullname}", WebUtility.HtmlEncode($"{recipient.FirstName} {recipient.LastName}"))
                .Replace("{firstname}", WebUtility.HtmlEncode(recipient.FirstName))
        };

        foreach (PreparedAttachment att in preparedAttachments.Where(a => a.IsInline))
        {
            MimePart part = new MimePart(att.ContentType)
            {
                Content = new MimeContent(new MemoryStream(att.Bytes)),
                ContentId = att.ContentId,
                ContentDisposition = new ContentDisposition(ContentDisposition.Inline)
            };
            bodyBuilder.LinkedResources.Add(part);
        }

        foreach (PreparedAttachment? att in preparedAttachments.Where(a => !a.IsInline))
        {
            bodyBuilder.Attachments.Add(att.FileName, new MemoryStream(att.Bytes), ContentType.Parse(att.ContentType));
        }

        message.Body = bodyBuilder.ToMessageBody();
        return message;
    }
}