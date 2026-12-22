using System.Collections.Concurrent;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Models;
using UniVerein.Api.Services;

namespace UniVerein.IntegrationTests.Infrastructure;

public class CapturingMailSender : ISystemMailSender
{
    public ConcurrentQueue<(Recipient Recipient, EmailRequest Request)> Sent { get; } = new();

    public Task<List<EmailResult>> SendBatchAsync(List<(Recipient Recipient, EmailRequest Request)> mails)
    {
        foreach ((Recipient Recipient, EmailRequest Request) mail in mails)
            Sent.Enqueue(mail);

        return Task.FromResult(mails.Select(m => new EmailResult { Email = m.Recipient.Email, Success = true }).ToList());
    }
}
