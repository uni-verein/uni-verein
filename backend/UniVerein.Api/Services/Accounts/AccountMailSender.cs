using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Serilog;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Models;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Services.Accounts;

public class AccountMailSender
{
    private const string FallbackClubName = "UniVerein";

    private readonly ISystemMailSender _mailSender;
    private readonly TenantRepository _repo;

    public AccountMailSender(ISystemMailSender mailSender, TenantRepository repo)
    {
        _mailSender = mailSender;
        _repo = repo;
    }

    public async Task<bool> SendPasswordResetAsync(string email, string username, string link, TimeSpan lifetime)
    {
        string clubName = await GetClubNameAsync();
        return await SendAsync(email, PasswordResetMailBuilder.Build(clubName, username, link, lifetime), "password reset");
    }

    public async Task<bool> SendInvitationAsync(string email, string link, DateTimeOffset expiresAt)
    {
        string clubName = await GetClubNameAsync();
        return await SendAsync(email, UserInvitationMailBuilder.Build(clubName, link, expiresAt), "invitation");
    }

    private async Task<bool> SendAsync(string email, EmailRequest request, string kind)
    {
        try
        {
            List<EmailResult> results = await _mailSender.SendBatchAsync([(new Recipient { Email = email }, request)]);
            bool sent = results.Count == 1 && results[0].Success;
            if (!sent)
                Log.Error("AccountMailSender: SendAsync -> The {Kind} mail could not be sent.", kind);

            return sent;
        }
        catch (Exception ex)
        {
            Log.Error("AccountMailSender: SendAsync -> The {Kind} mail threw {ExceptionType}.", kind, ex.GetType().Name);
            return false;
        }
    }

    private async Task<string> GetClubNameAsync()
    {
        string? name = await _repo.Query<WebPageConfigEntity>()
            .Where(x => x.DeletedAt == null)
            .Select(x => x.PageName)
            .FirstOrDefaultAsync();

        return string.IsNullOrWhiteSpace(name) ? FallbackClubName : name;
    }
}
