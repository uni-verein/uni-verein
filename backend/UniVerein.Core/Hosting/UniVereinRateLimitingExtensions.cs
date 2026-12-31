using System;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using UniVerein.Api.Services;
using UniVerein.Api.Tenancy;

namespace UniVerein.Api.Hosting;

internal static class UniVereinRateLimitingExtensions
{
    internal static IServiceCollection AddUniVereinRateLimiting(this IServiceCollection services)
    {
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
                Log.Warning("UniVereinRateLimitingExtensions: Rate limit exceeded on {Method} {Path}.",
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

        return services;
    }
}
