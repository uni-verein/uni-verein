using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Services;

public class UserIdentityBackfillService
{
    private readonly TenantRepository _repo;
    private readonly ILookupNormalizer _normalizer;
    private readonly CryptoService _crypto;

    public UserIdentityBackfillService(TenantRepository repo, ILookupNormalizer normalizer, CryptoService crypto)
    {
        _repo = repo;
        _normalizer = normalizer;
        _crypto = crypto;
    }

    public static Task RunForAllTenantsAsync(IServiceScopeFactory scopeFactory)
    {
        return scopeFactory.ForEachTenantAsync(services =>
            services.GetRequiredService<UserIdentityBackfillService>().RunAsync());
    }

    public async Task<int> RunAsync()
    {
        List<UserEntity> users = await _repo.Query<UserEntity>()
            .IgnoreQueryFilters(QueryFilter.SOFT_DELETE)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
            .ToListAsync();

        HashSet<string> claimedEmails = new(StringComparer.Ordinal);
        int changed = 0;

        foreach (UserEntity user in users)
        {
            bool dirty = false;

            string? normalizedName = _normalizer.NormalizeName(user.UserName);
            if (user.NormalizedUserName != normalizedName)
            {
                user.NormalizedUserName = normalizedName;
                dirty = true;
            }

            string? normalizedEmail = _normalizer.NormalizeEmail(ReadEmail(user));
            if (user.DeletedAt == null && normalizedEmail != null && !claimedEmails.Add(normalizedEmail))
            {
                Log.Warning("UserIdentityBackfillService: User {UserId} shares the e-mail address of another user, the address is kept but the user cannot be found by it.", user.Id);
                normalizedEmail = null;
            }

            if (user.NormalizedEmail != normalizedEmail)
            {
                user.NormalizedEmail = normalizedEmail;
                dirty = true;
            }

            if (string.IsNullOrEmpty(user.SecurityStamp))
            {
                user.SecurityStamp = Guid.NewGuid().ToString("N");
                dirty = true;
            }

            if (string.IsNullOrEmpty(user.ConcurrencyStamp))
            {
                user.ConcurrencyStamp = Guid.NewGuid().ToString("N");
                dirty = true;
            }

            if (dirty)
                changed++;
        }

        if (changed > 0)
        {
            try
            {
                await _repo.SaveChangesAsync();
                Log.Information("UserIdentityBackfillService: Prepared {Count} users for the sign-in with ASP.NET Core Identity.", changed);
            }
            catch (DbUpdateException ex)
            {
                _repo.ClearChangeTracker();
                Log.Error("UserIdentityBackfillService: Preparing the users failed, {ExceptionType}. Users that were not prepared cannot log in.", ex.GetType().Name);
            }
        }

        return changed;
    }

    private string? ReadEmail(UserEntity user)
    {
        try
        {
            return _crypto.Decrypt(user.Email);
        }
        catch (Exception ex) when (ex is FormatException or System.Security.Cryptography.CryptographicException)
        {
            Log.Warning("UserIdentityBackfillService: The e-mail address of user {UserId} cannot be decrypted.", user.Id);
            return null;
        }
    }
}
