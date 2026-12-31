using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using Serilog;

namespace UniVerein.Api.Services;

public static class DefaultDataSeeder
{
    public const string AdminUsername = "Admin";

    public static async Task EnsureDefaultTenantAsync(GlobalRepository tenants)
    {
        if (await tenants.Query<TenantEntity>().AnyAsync(t => t.Id == TenantEntity.DefaultId))
            return;

        tenants.Add(new TenantEntity
        {
            Id = TenantEntity.DefaultId,
            Name = "Default",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await tenants.SaveChangesAsync();
        Log.Information("Seeding: Default tenant {TenantId} created.", TenantEntity.DefaultId);
    }

    public static async Task SeedAsync(GlobalRepository tenants, TenantRepository users,
        IPasswordHasher<UserEntity> hasher, string? adminPassword = null)
    {
        await EnsureDefaultTenantAsync(tenants);

        if (adminPassword != null && !await users.Query<UserEntity>().IgnoreQueryFilters(QueryFilter.SOFT_DELETE).AnyAsync())
        {
            UserEntity admin = new()
            {
                Id = Guid.NewGuid(),
                Username = AdminUsername,
                Role = UserRole.ADMIN
            };
            admin.PasswordHash = hasher.HashPassword(admin, adminPassword);
            Guid id = admin.Id;
            users.Add(admin);
            await users.SaveChangesAsync();
            Log.Information("Seeding: Admin user {UserId} created.", id);
        }
    }
}
