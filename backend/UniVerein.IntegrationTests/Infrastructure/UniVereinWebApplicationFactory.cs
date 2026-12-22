using UniVerein.Api;
using UniVerein.Api.Services;
using UniVerein.Api.Services.Calendar;
using UniVerein.Api.Services.LoginNotification;
using UniVerein.Api.Security;
using UniVerein.Api.Tenancy;
using UniVerein.Api.Services.Firmware;
using UniVerein.Api.Services.Receipts;
using UniVerein.Api.Backup;
using UniVerein.Api.Persistence;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace UniVerein.IntegrationTests.Infrastructure;

public class UniVereinWebApplicationFactory : WebApplicationFactory<Startup>, IAsyncLifetime
{
    private readonly SqliteConnection _keepAliveConnection;
    private readonly string _connectionString;
    public MutableFakeTimeProvider FakeTime { get; set; } = new();

    private static readonly string TestDirectory =
        Path.GetDirectoryName(typeof(UniVereinWebApplicationFactory).Assembly.Location)!;

    public UniVereinWebApplicationFactory()
    {
        // A named shared-cache database gives every DbContext its own connection. With one connection shared by all of
        // them, a request still running in the background (e.g. the token validation of a SignalR poll) collides with
        // the test thread ("database is locked", "unable to delete/modify user-function due to active statements").
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = $"test-{Guid.NewGuid():N}",
            Mode = SqliteOpenMode.Memory,
            Cache = SqliteCacheMode.Shared
        }.ToString();
        _keepAliveConnection = new SqliteConnection(_connectionString);
        _keepAliveConnection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            string settingsPath = Path.Combine(TestDirectory, "appsettings.Testing.json");
            config.AddJsonFile(settingsPath, optional: false, reloadOnChange: false);
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.RemoveAll<IBackupProvider>();
            services.RemoveAll<ITenantMigrationRunner>();
            services.RemoveAll<MailService>();
            services.AddScoped<MailService, FakeMailService>();
            services.AddScoped<IBackupProvider>(sp => new SqliteBackupProvider(sp.GetRequiredService<AppDbContext>()));
            services.AddScoped<ITenantMigrationRunner, NoOpMigrationRunner>();
            services.AddSingleton<TimeProvider>(FakeTime);
            services.AddTransient<IStartupFilter, ReverseProxyPeerStartupFilter>();

            Type[] timerServices =
            [
                typeof(ContributionBackgroundService), typeof(FirmwareCheckBackgroundService),
                typeof(PendingSelfEnrollmentCleanupService), typeof(CalendarReminderBackgroundService),
                typeof(ReceiptFileMaintenanceService)
            ];
            foreach (ServiceDescriptor descriptor in services
                         .Where(d => d.ServiceType == typeof(IHostedService) &&
                                     d.ImplementationType != null && timerServices.Contains(d.ImplementationType))
                         .ToList())
                services.Remove(descriptor);

            services.AddDbContext<AppDbContext>(options =>
            {
                options.UseSqlite(_connectionString)
                    .ReplaceService<IModelCustomizer, SqliteDateTimeOffsetCustomizer>();
            });
        });
        builder.UseEnvironment("Testing");
    }

    public async Task InitializeAsync()
    {
        using IServiceScope scope = Services.CreateScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Database.EnsureCreatedAsync();
        await SeedDatabaseAsync(db);
    }

    public new async Task DisposeAsync()
    {
        await _keepAliveConnection.DisposeAsync();
    }

    public async Task ResetDatabaseAsync()
    {
        using IServiceScope scope = Services.CreateScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        scope.ServiceProvider.GetRequiredService<LoginAttemptTracker>().Clear();
        scope.ServiceProvider.GetRequiredService<AccountLockoutTracker>().Clear();
        scope.ServiceProvider.GetRequiredService<LoginNotificationQueue>().Clear();

        List<Guid> tenantIds = await db.Tenants.Select(t => t.Id).ToListAsync();
        foreach (Guid tenantId in tenantIds)
        {
            using IServiceScope tenantScope = Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
            AppDbContext tenantDb = tenantScope.ServiceProvider.GetRequiredService<AppDbContext>();
            tenantDb.AuditLogs.RemoveRange(tenantDb.AuditLogs.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.Notifications.RemoveRange(tenantDb.Notifications.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.CalendarReminderLogs.RemoveRange(tenantDb.CalendarReminderLogs.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.CalendarFeedTokens.RemoveRange(tenantDb.CalendarFeedTokens.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.UserInvitations.RemoveRange(tenantDb.UserInvitations.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.UserRecoveryCodes.RemoveRange(tenantDb.UserRecoveryCodes.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.UserDevices.RemoveRange(tenantDb.UserDevices.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.CalendarSettings.RemoveRange(tenantDb.CalendarSettings.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.CalendarEventSubscriptions.RemoveRange(tenantDb.CalendarEventSubscriptions.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.CalendarEventParticipants.RemoveRange(tenantDb.CalendarEventParticipants.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.CalendarEvents.RemoveRange(tenantDb.CalendarEvents.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.CalendarCategories.RemoveRange(tenantDb.CalendarCategories.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.Contributions.RemoveRange(tenantDb.Contributions.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.ContributionPlans.RemoveRange(tenantDb.ContributionPlans.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.CreditorConfigs.RemoveRange(tenantDb.CreditorConfigs.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.LinkSettings.RemoveRange(tenantDb.LinkSettings.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.MailSettings.RemoveRange(tenantDb.MailSettings.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.PendingSelfEnrollments.RemoveRange(tenantDb.PendingSelfEnrollments.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.MemberCategories.RemoveRange(tenantDb.MemberCategories.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.Members.RemoveRange(tenantDb.Members.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.SepaExports.RemoveRange(tenantDb.SepaExports.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.Users.RemoveRange(tenantDb.Users.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.WebPageConfigs.RemoveRange(tenantDb.WebPageConfigs.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            tenantDb.EnrollFormSettings.RemoveRange(tenantDb.EnrollFormSettings.IgnoreQueryFilters(QueryFilter.SOFT_DELETE));
            await tenantDb.SaveChangesAsync();
        }

        db.Tenants.RemoveRange(db.Tenants.Where(t => t.Id != TenantEntity.DefaultId));
        await db.SaveChangesAsync();

        await SeedDatabaseAsync(db);
    }

    private static async Task SeedDatabaseAsync(AppDbContext db)
    {
        await DefaultDataSeeder.EnsureDefaultTenantAsync(new GlobalRepository(db));

        if (!db.Users.Any())
        {
            db.Users.Add(new UserEntity()
            {
                Id = Guid.NewGuid(),
                Username = "admin",
                PasswordHash = CryptoService.HashPassword("Test1234!"),
                SecurityStamp = JwtTestHelper.TestSecurityStamp,
                Role = UserRole.ADMIN,
                CreatedAt = DateTimeOffset.UtcNow,
                FailedAttempts = 0,
                BlockingLoginTimeout = null
            });

            await db.SaveChangesAsync();
        }

        await EnsureMemberCategoriesAsync(db);
    }

    // The application finds the default categories by key. They must therefore exist (and be visible) in every test,
    // with fixed ids so that tests can refer to them.
    private static async Task EnsureMemberCategoriesAsync(AppDbContext db)
    {
        (string Id, string Key)[] categories =
        [
            (TestCategoryIds.Student, MemberCategoryKeys.Student),
            (TestCategoryIds.Alumni, MemberCategoryKeys.Alumni),
            (TestCategoryIds.Other, MemberCategoryKeys.Other),
            (TestCategoryIds.All, MemberCategoryKeys.All),
            (TestCategoryIds.BoardOfDirectors, MemberCategoryKeys.BoardOfDirectors)
        ];

        foreach ((string id, string key) in categories)
        {
            MemberCategoryEntity? existing = await db.MemberCategories.IgnoreQueryFilters(QueryFilter.SOFT_DELETE)
                .FirstOrDefaultAsync(x => x.Id == Guid.Parse(id));
            if (existing == null)
                db.MemberCategories.Add(new MemberCategoryEntity { Id = Guid.Parse(id), Category = key, Name = key });
            else if (existing.DeletedAt != null)
                existing.DeletedAt = null;
        }

        await db.SaveChangesAsync();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _keepAliveConnection.Dispose();
    }
}