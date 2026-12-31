using Microsoft.Extensions.DependencyInjection;
using UniVerein.Api.Services;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;

namespace UniVerein.Testing;

public static class TenantTestData
{
    public const string Password = "Test-1234!";

    public static async Task<Guid> CreateTenantAsync(IServiceProvider services, string name)
    {
        Guid tenantId = Guid.NewGuid();
        using IServiceScope scope = services.CreateScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Tenants.Add(new TenantEntity { Id = tenantId, Name = name });
        await db.SaveChangesAsync();
        return tenantId;
    }

    public static async Task<Guid> CreateUserAsync(IServiceProvider services, Guid tenantId, UserRole role, string username)
    {
        Guid userId = Guid.NewGuid();
        using IServiceScope scope = services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Users.Add(new UserEntity
        {
            Id = userId,
            Username = username,
            PasswordHash = CryptoService.HashPassword(Password),
            SecurityStamp = JwtTestHelper.TestSecurityStamp,
            Role = role
        });
        await db.SaveChangesAsync();
        return userId;
    }
}
