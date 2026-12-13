using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Serilog;
using UniVerein.Api.Security;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Services;

public class DeviceTrackingService
{
    public static readonly TimeSpan DeviceRetention = TimeSpan.FromDays(365);

    private readonly TenantRepository _repo;
    private readonly CryptoService _crypto;
    private readonly TimeProvider _timeProvider;

    public DeviceTrackingService(TenantRepository repo, CryptoService crypto, TimeProvider timeProvider)
    {
        _repo = repo;
        _crypto = crypto;
        _timeProvider = timeProvider;
    }

    public async Task<bool> IsNewDeviceAsync(Guid userId, HttpContext context)
    {
        string? token = DeviceCookie.TryRead(context.Request);
        string? hash = token == null ? null : _crypto.Hash(token);

        List<string> hashes = await _repo.Query<UserDeviceEntity>()
            .Where(d => d.UserId == userId)
            .Select(d => d.TokenHash)
            .ToListAsync();

        return hashes.Count > 0 && (hash == null || !hashes.Contains(hash));
    }

    public async Task RegisterAsync(Guid userId, HttpContext context)
    {
        try
        {
            DateTimeOffset now = _timeProvider.GetUtcNow();
            string token = DeviceCookie.TryRead(context.Request) ?? DeviceCookie.CreateToken();
            string hash = _crypto.Hash(token);

            UserDeviceEntity? device = await _repo.Query<UserDeviceEntity>().FirstOrDefaultAsync(d => d.UserId == userId && d.TokenHash == hash);
            if (device == null)
            {
                _repo.Add(new UserDeviceEntity { UserId = userId, TokenHash = hash, LastSeenAt = now });
                await _repo.Query<UserDeviceEntity>().Where(d => d.LastSeenAt < now - DeviceRetention).ExecuteDeleteAsync();
            }
            else
            {
                device.LastSeenAt = now;
            }

            await _repo.SaveChangesAsync();
            DeviceCookie.Append(context, token, now);
        }
        catch (Exception ex)
        {
            Log.Error("DeviceTrackingService: RegisterAsync -> Registering a device of user {UserId} threw {ExceptionType}.",
                userId, ex.GetType().Name);
        }
    }
}
