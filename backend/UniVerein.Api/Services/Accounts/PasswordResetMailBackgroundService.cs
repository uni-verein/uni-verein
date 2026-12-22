using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using UniVerein.Api.Security;
using UniVerein.Api.Services;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Services.Accounts;

public class PasswordResetMailBackgroundService : BackgroundService
{
    private readonly PasswordResetMailQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly AccountTokenOptions _options;

    public PasswordResetMailBackgroundService(PasswordResetMailQueue queue, IServiceScopeFactory scopeFactory,
        AccountTokenOptions options)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _options = options;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            PasswordResetMailJob job;
            try
            {
                job = await _queue.DequeueAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                await SendAsync(job);
            }
            catch (Exception ex)
            {
                Log.Error("PasswordResetMailBackgroundService: ExecuteAsync -> Sending the reset mail to user {UserId} threw {ExceptionType}.",
                    job.UserId, ex.GetType().Name);
            }
        }
    }

    private async Task SendAsync(PasswordResetMailJob job)
    {
        using IServiceScope scope = _scopeFactory.CreateTenantScope(job.TenantId);
        CryptoService crypto = scope.ServiceProvider.GetRequiredService<CryptoService>();
        TenantRepository repo = scope.ServiceProvider.GetRequiredService<TenantRepository>();
        AccountMailSender sender = scope.ServiceProvider.GetRequiredService<AccountMailSender>();

        UserEntity? user = await repo.Query<UserEntity>().FirstOrDefaultAsync(u => u.Id == job.UserId);
        string email = crypto.Decrypt(user?.Email) ?? string.Empty;
        if (user == null || string.IsNullOrWhiteSpace(email))
            return;

        string link = AccountLinkBuilder.Build(job.BaseUrl, AccountLinkBuilder.ResetPasswordPath, user.Id, job.Token);
        if (await sender.SendPasswordResetAsync(email, user.Username, link, _options.PasswordResetLifetime))
            Log.Information("PasswordResetMailBackgroundService: SendAsync -> Sent the reset mail to user {UserId}.", user.Id);
    }
}
