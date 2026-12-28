using System;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using UniVerein.Api.Editions;
using UniVerein.Api.Backup;
using UniVerein.Api.Extensions;
using UniVerein.Api.Persistence;
using UniVerein.Api.Security;
using UniVerein.Api.Tenancy;
using Microsoft.EntityFrameworkCore;
using UniVerein.Api.Services;
using UniVerein.Api.Services.Accounts;
using UniVerein.Api.Services.Sepa;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using UniVerein.Api.Services.Demo;
using UniVerein.Api.Services.Firmware;
using UniVerein.Api.Services.Receipts;
using UniVerein.Api.Storage;
using UniVerein.Api.Services.Calendar;
using UniVerein.Api.Services.LoginNotification;
using Microsoft.AspNetCore.Http;
using IPNetwork = System.Net.IPNetwork;

namespace UniVerein.Api
{
    public class Startup
    {
        private readonly IConfiguration _configuration;
        private readonly IEditionInfo? _edition;

        public Startup(IConfiguration configuration, IEditionInfo? edition = null)
        {
            _configuration = configuration;
            _edition = edition;
        }

        public void ConfigureServices(IServiceCollection services)
        {
            services.AddEditions(_edition);
            services.AddSignalR();
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<LoginAttemptTracker>();
            services.AddSingleton<AccountLockoutTracker>();
            services.AddControllers().AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
            });

            string? connectionString = _configuration.GetConnectionString("Default");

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
            services.AddScoped<TenantContext>();
            services.AddScoped<ITenantProvider>(sp => sp.GetRequiredService<TenantContext>());
            services.AddSingleton<IKeyProvider, ConfigurationKeyProvider>();
            services.AddSingleton<IFileStorage, LocalFileStorage>();
            services.AddScoped<IBackupProvider, PgDumpBackupProvider>();
            services.AddScoped<ITenantMigrationRunner, DatabaseMigrationRunner>();
            services.AddScoped(sp => new CryptoService(sp.GetRequiredService<IKeyProvider>()));
            services.AddScoped<SepaService>();
            services.AddScoped<JwtService>();
            services.AddScoped<TwoFactorService>();
            services.AddScoped<UserIdentityBackfillService>();
            services.AddScoped<UserAccountService>();
            services.AddScoped<IPublicBaseUrlResolver, PublicBaseUrlResolver>();
            services.AddScoped<AccountMailSender>();
            services.AddScoped<PasswordResetService>();
            services.AddScoped<UserInvitationService>();
            services.AddScoped<IFirstAdminInviter, FirstAdminInviter>();
            services.AddSingleton<PasswordResetMailQueue>();
            services.AddScoped<DeviceTrackingService>();
            services.AddSingleton<LoginNotificationQueue>();
            services.AddScoped<MailService>();
            services.AddScoped<ISystemMailSender>(sp => sp.GetRequiredService<MailService>());
            services.AddScoped<ContributionService>();
            services.AddScoped<AuditService>();
            services.AddScoped<MemberService>();
            services.AddScoped<BackupService>();
            services.AddScoped<ReceiptService>();
            services.AddScoped<ReceiptFileBackfillService>();
            services.AddSingleton<ReceiptFileMaintenanceQueue>();
            services.AddScoped<IncomeService>();
            services.AddScoped<FinanceAnalyticsService>();
            services.AddScoped<ClubIdentityService>();
            services.AddScoped<AcknowledgementService>();
            services.AddScoped<BookingNumberService>();
            services.AddScoped<EurExportService>();
            services.AddSingleton<EurWorkbookWriter>();
            services.AddSingleton<AcknowledgementPdfService>();
            services.AddScoped<ReceiptNotificationService>();
            services.AddScoped<ReferenceDataService>();
            services.AddScoped<IReferenceDataSeeder, ReferenceDataSeeder>();
            services.AddScoped<PendingSelfEnrollmentService>();
            services.AddScoped<SelfEnrollmentNotificationService>();
            services.AddScoped<CalendarNotificationService>();
            services.AddScoped<CalendarReminderService>();
            services.AddSingleton(sp => new CalendarMailQueue(sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<IConfiguration>().GetValue(CalendarMailQueue.TenantLimitConfigKey, 0)));

            services.AddScoped<DemoDataService>();
            if (DemoMode.IsResetEnabled(_configuration))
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
            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidIssuer = _configuration["Jwt:Issuer"],
                        ValidateIssuerSigningKey = true
                    };

                    options.Events = new JwtBearerEvents
                    {
                        OnMessageReceived = context =>
                        {
                            if (!context.Request.Headers.ContainsKey("Authorization") &&
                                AuthCookie.TryRead(context.Request, out string cookieToken) &&
                                (AuthCookie.IsSafeMethod(context.Request) || AuthCookie.HasCsrfHeader(context.Request)))
                            {
                                context.Token = cookieToken;
                            }

                            return Task.CompletedTask;
                        },
                        OnTokenValidated = async context =>
                        {
                            string? userIdClaim = context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                            string? roleClaim = context.Principal?.FindFirst(ClaimTypes.Role)?.Value;
                            string? stampClaim = context.Principal?.FindFirst(AppClaimTypes.SecurityStamp)?.Value;
                            string? tenantClaim = context.Principal?.FindFirst(AppClaimTypes.Tenant)?.Value;
                            bool valid = false;
                            if (Guid.TryParse(userIdClaim, out Guid userId) &&
                                Enum.TryParse(roleClaim, out UserRole role) && Enum.IsDefined(role) &&
                                !string.IsNullOrEmpty(stampClaim) &&
                                Guid.TryParse(tenantClaim, out Guid tokenTenantId))
                            {
                                TenantRepository tenantRepo = context.HttpContext.RequestServices.GetRequiredService<TenantRepository>();
                                valid = tokenTenantId == tenantRepo.CurrentTenantId && await tenantRepo.Query<UserEntity>().AnyAsync(u =>
                                    u.Id == userId && u.Role == role && u.SecurityStamp == stampClaim);
                            }

                            if (!valid)
                            {
                                Log.Warning("Startup: Rejected token of unknown, deleted or changed user or revoked session {UserId} on {Method} {Path}.",
                                    userId, context.Request.Method, RequestLogSanitizer.Redact(context.Request.Path));
                                context.Fail("The user of this token does not exist, has another role or the session was revoked.");
                            }
                        },
                        OnAuthenticationFailed = context =>
                        {
                            Log.Warning("Startup: JWT authentication failed on {Method} {Path}, {ExceptionType}.",
                                context.Request.Method, RequestLogSanitizer.Redact(context.Request.Path), context.Exception.GetType().Name);
                            return Task.CompletedTask;
                        },
                        OnForbidden = context =>
                        {
                            Log.Warning("Startup: User {UserId} with role {Role} is not allowed to access {Method} {Path}.",
                                context.HttpContext.GetActorId(), context.HttpContext.User.FindFirst(ClaimTypes.Role)?.Value ?? "none",
                                context.Request.Method, RequestLogSanitizer.Redact(context.Request.Path));
                            return Task.CompletedTask;
                        }
                    };
                });

            services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<IKeyProvider, IHttpContextAccessor>((options, keys, accessor) =>
                {
                    options.TokenValidationParameters.IssuerSigningKeyResolver = (_, _, _, _) =>
                    {
                        Guid? tenantId = CurrentTenantId(accessor);
                        return tenantId == null
                            ? []
                            : [new SymmetricSecurityKey(keys.GetJwtSigningKey(tenantId.Value))];
                    };
                    options.TokenValidationParameters.AudienceValidator = (audiences, _, _) =>
                    {
                        Guid? tenantId = CurrentTenantId(accessor);
                        return tenantId != null && audiences.Contains(TokenAudience.For(tenantId.Value));
                    };
                });

            services.AddAuthorization(options =>
            {
                options.FallbackPolicy = new AuthorizationPolicyBuilder()
                    .RequireAuthenticatedUser()
                    .Build();
            });
            services.AddExceptionHandler<GlobalExceptionHandler>();
            services.AddProblemDetails();

            string[] corsAllowedOrigins = _configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                                          ?? Array.Empty<string>();

            services.AddCors(options =>
            {
                options.AddPolicy("AllowFrontend", policy =>
                {
                    policy
                        .WithOrigins(corsAllowedOrigins)
                        .AllowAnyHeader()
                        .AllowAnyMethod();
                });
            });

            static int GetPermitLimit(HttpContext httpContext, string key, int defaultValue)
            {
                return httpContext.RequestServices.GetRequiredService<IConfiguration>().GetValue(key, defaultValue);
            }

            static void AddIpRateLimitPolicy(RateLimiterOptions options, string policyName, string configKey, int defaultPermitLimit)
            {
                options.AddPolicy(policyName, httpContext =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: httpContext.RequestServices.GetRequiredService<IRateLimitKeyProvider>().GetPartitionKey(httpContext),
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = GetPermitLimit(httpContext, configKey, defaultPermitLimit),
                            Window = TimeSpan.FromMinutes(15),
                            QueueLimit = 0,
                            AutoReplenishment = true
                        }));
            }

            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = (context, _) =>
                {
                    Log.Warning("Startup: Rate limit exceeded on {Method} {Path}.",
                        context.HttpContext.Request.Method, RequestLogSanitizer.Redact(context.HttpContext.Request.Path));
                    return ValueTask.CompletedTask;
                };

                AddIpRateLimitPolicy(options, "self-enrollment", "RateLimiting:SelfEnrollment:PermitLimit", 5);
                AddIpRateLimitPolicy(options, "self-enrollment-read", "RateLimiting:SelfEnrollment:ReadPermitLimit", 20);
                AddIpRateLimitPolicy(options, "self-enrollment-embed-policy", "RateLimiting:SelfEnrollment:EmbedPolicyPermitLimit", 300);
                AddIpRateLimitPolicy(options, "self-enrollment-confirm", "RateLimiting:SelfEnrollment:ConfirmPermitLimit", 10);
                AddIpRateLimitPolicy(options, "auth-login", "RateLimiting:AuthLogin:PermitLimit", 20);
                AddIpRateLimitPolicy(options, "auth-password-reset", "RateLimiting:PasswordReset:PermitLimit", 10);
                AddIpRateLimitPolicy(options, "setup", "RateLimiting:Setup:PermitLimit", 20);
                AddIpRateLimitPolicy(options, "setup-status", "RateLimiting:SetupStatus:PermitLimit", 300);
                // Calendar apps poll feeds regularly and many members may share one IP (e.g. a university network).
                AddIpRateLimitPolicy(options, "calendar-feed", "RateLimiting:CalendarFeed:PermitLimit", 300);
                AddIpRateLimitPolicy(options, "public-calendar", "RateLimiting:PublicCalendar:PermitLimit", 300);
            });
        }

        public void Configure(IApplicationBuilder app)
        {
            app.UseFeatureGatedControllers();

            app.UseForwardedHeaders(new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedFor,
                ForwardedForHeaderName = "X-Real-IP",
                KnownIPNetworks =
                {
                    IPNetwork.Parse("172.16.0.0/12"),
                    IPNetwork.Parse("192.168.0.0/16")
                }
            });

            app.UseSerilogRequestLogging(options =>
            {
                options.GetLevel = RequestLogLevel.GetLevel;
                options.GetMessageTemplateProperties = RequestLogSanitizer.GetMessageTemplateProperties;
                options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
                {
                    TenantResolution? resolution = httpContext.GetTenantResolution();
                    if (resolution != null)
                        diagnosticContext.Set("TenantId", resolution.TenantId);
                };
            });
            app.UseExceptionHandler();

            app.UseCors("AllowFrontend");
            app.UseTenantResolution();
            app.UseRateLimiter();
            app.UseAuthentication();
            app.UseAuthorization();
        }

        private static Guid? CurrentTenantId(IHttpContextAccessor accessor)
        {
            return accessor.HttpContext?.GetTenantResolution()?.TenantId;
        }
    }
}