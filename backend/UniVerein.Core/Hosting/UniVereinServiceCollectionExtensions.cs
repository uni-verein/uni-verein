using System.Linq;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System;
using System.Reflection;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Extensions.Hosting;
using Serilog;
using UniVerein.Api.Backup;
using UniVerein.Api.Editions;
using UniVerein.Api.Extensions;
using UniVerein.Api.Persistence;
using UniVerein.Api.Security;
using UniVerein.Api.Services.Accounts;
using UniVerein.Api.Services.Calendar;
using UniVerein.Api.Services.Demo;
using UniVerein.Api.Services.Firmware;
using UniVerein.Api.Services.LoginNotification;
using UniVerein.Api.Services.Receipts;
using UniVerein.Api.Services.Sepa;
using UniVerein.Api.Services;
using UniVerein.Api.Storage;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities.Enums;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Hosting;

public static class UniVereinServiceCollectionExtensions
{
    public static IServiceCollection AddUniVereinCore(this IServiceCollection services, IConfiguration configuration,
        Action<UniVereinOptions>? configure = null)
    {
        UniVereinOptions options = new();
        configure?.Invoke(options);

        services.TryAddSingleton(_ => new DiagnosticContext(null));
        services.TryAddSingleton<IDiagnosticContext>(sp => sp.GetRequiredService<DiagnosticContext>());

        services.TryAddSingleton(options);
        services.AddEditions(options.Edition == null ? null : new EditionInfo(options.Edition.Value));
        services.AddSignalR();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<LoginAttemptTracker>();
        services.TryAddSingleton<AccountLockoutTracker>();
        services.AddControllers().AddJsonOptions(json =>
        {
            json.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        }).ConfigureApplicationPartManager(AddCoreApplicationPart);

        string? connectionString = configuration.GetConnectionString("Default");

        services.TryAddScoped<ITenantConnectionInitializer>(sp =>
            sp.GetRequiredService<IConfiguration>().GetValue<bool>(TenancyOptions.RowLevelSecurityKey)
                ? new PostgresTenantConnectionInitializer()
                : new NoOpTenantConnectionInitializer());

        services.AddUniVereinData(string.IsNullOrEmpty(connectionString)
            ? null
            : opt =>
            {
                if (connectionString.Contains("Data Source"))
                    opt.UseSqlite(connectionString);
                else
                    opt.UseNpgsql(connectionString);
            });

        services.AddUniVereinIdentity();
        services.AddTenancy();
        services.TryAddScoped<TenantContext>();
        services.TryAddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.TryAddSingleton<IKeyProvider, ConfigurationKeyProvider>();
        services.TryAddSingleton<IFileStorage>(sp => options.ReceiptStoragePath == null
            ? new LocalFileStorage(sp.GetRequiredService<IConfiguration>())
            : new LocalFileStorage(options.ReceiptStoragePath));
        services.TryAddScoped<IBackupProvider, PgDumpBackupProvider>();
        services.TryAddScoped<ITenantMigrationRunner, DatabaseMigrationRunner>();
        services.TryAddScoped(sp => new CryptoService(sp.GetRequiredService<IKeyProvider>()));
        services.TryAddScoped<SepaService>();
        services.TryAddScoped<JwtService>();
        services.TryAddScoped<TwoFactorService>();
        services.TryAddScoped<UserIdentityBackfillService>();
        services.TryAddScoped<UserAccountService>();
        services.TryAddScoped<IPublicBaseUrlResolver, PublicBaseUrlResolver>();
        services.TryAddScoped<AccountMailSender>();
        services.TryAddScoped<PasswordResetService>();
        services.TryAddScoped<UserInvitationService>();
        services.TryAddScoped<IFirstAdminInviter, FirstAdminInviter>();
        services.TryAddSingleton<PasswordResetMailQueue>();
        services.TryAddScoped<DeviceTrackingService>();
        services.TryAddSingleton<LoginNotificationQueue>();
        services.TryAddScoped<MailService>();
        services.TryAddScoped<ISystemMailSender>(sp => sp.GetRequiredService<MailService>());
        services.TryAddScoped<ContributionService>();
        services.TryAddScoped<AuditService>();
        services.TryAddScoped<MemberService>();
        services.TryAddScoped<BackupService>();
        services.TryAddScoped<ReceiptService>();
        services.TryAddScoped<ReceiptFileBackfillService>();
        services.TryAddSingleton<ReceiptFileMaintenanceQueue>();
        services.TryAddScoped<IncomeService>();
        services.TryAddScoped<FinanceAnalyticsService>();
        services.TryAddScoped<ClubIdentityService>();
        services.TryAddScoped<AcknowledgementService>();
        services.TryAddScoped<BookingNumberService>();
        services.TryAddScoped<EurExportService>();
        services.TryAddSingleton<EurWorkbookWriter>();
        services.TryAddSingleton<AcknowledgementPdfService>();
        services.TryAddScoped<ReceiptNotificationService>();
        services.TryAddScoped<ReferenceDataService>();
        services.TryAddScoped<IReferenceDataSeeder, ReferenceDataSeeder>();
        services.TryAddScoped<PendingSelfEnrollmentService>();
        services.TryAddScoped<SelfEnrollmentNotificationService>();
        services.TryAddScoped<CalendarNotificationService>();
        services.TryAddScoped<CalendarReminderService>();
        services.TryAddSingleton(sp => new CalendarMailQueue(sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<IConfiguration>().GetValue(CalendarMailQueue.TenantLimitConfigKey, 0)));

        services.TryAddScoped<DemoDataService>();
        if (DemoMode.IsResetEnabled(configuration))
            services.AddHostedService<DemoResetBackgroundService>();

        services.AddHostedService<ContributionBackgroundService>();
        services.AddHttpClient<FirmwareService>();
        services.AddHostedService<FirmwareCheckBackgroundService>();
        services.AddHostedService<ReceiptFileMaintenanceService>();
        services.AddHostedService<PendingSelfEnrollmentCleanupService>();
        services.AddHostedService<CalendarMailBackgroundService>();
        services.AddHostedService<LoginNotificationBackgroundService>();
        services.AddHostedService<PasswordResetMailBackgroundService>();
        services.AddHostedService<CalendarReminderBackgroundService>();
        services.AddHttpContextAccessor();

        AuthenticationBuilder authentication = services.AddUniVereinAuthentication(configuration);
        options.ConfigureAuthentication?.Invoke(authentication);

        services.AddAuthorization(authorization =>
        {
            authorization.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();
        });
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails();

        string[] corsAllowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                                      ?? Array.Empty<string>();

        services.AddCors(cors =>
        {
            cors.AddPolicy("AllowFrontend", policy =>
            {
                policy
                    .WithOrigins(corsAllowedOrigins)
                    .AllowAnyHeader()
                    .AllowAnyMethod();
            });
        });

        services.AddUniVereinRateLimiting();

        return services;
    }

    private static void AddCoreApplicationPart(ApplicationPartManager partManager)
    {
        Assembly core = typeof(UniVereinServiceCollectionExtensions).Assembly;
        if (!partManager.ApplicationParts.OfType<AssemblyPart>().Any(part => part.Assembly == core))
            partManager.ApplicationParts.Add(new AssemblyPart(core));
    }
}
