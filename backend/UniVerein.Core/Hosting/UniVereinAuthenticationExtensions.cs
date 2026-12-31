using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using UniVerein.Api.Extensions;
using UniVerein.Api.Security;
using UniVerein.Api.Services;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;

namespace UniVerein.Api.Hosting;

internal static class UniVereinAuthenticationExtensions
{
    internal static AuthenticationBuilder AddUniVereinAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        AuthenticationBuilder authentication = services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme);
        authentication.AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidIssuer = configuration["Jwt:Issuer"],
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
                            Log.Warning("UniVereinAuthenticationExtensions: Rejected token of unknown, deleted or changed user or revoked session {UserId} on {Method} {Path}.",
                                userId, context.Request.Method, RequestLogSanitizer.Redact(context.Request.Path));
                            context.Fail("The user of this token does not exist, has another role or the session was revoked.");
                        }
                    },
                    OnAuthenticationFailed = context =>
                    {
                        Log.Warning("UniVereinAuthenticationExtensions: JWT authentication failed on {Method} {Path}, {ExceptionType}.",
                            context.Request.Method, RequestLogSanitizer.Redact(context.Request.Path), context.Exception.GetType().Name);
                        return Task.CompletedTask;
                    },
                    OnForbidden = context =>
                    {
                        Log.Warning("UniVereinAuthenticationExtensions: User {UserId} with role {Role} is not allowed to access {Method} {Path}.",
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

        return authentication;
    }

    private static Guid? CurrentTenantId(IHttpContextAccessor accessor)
    {
        return accessor.HttpContext?.GetTenantResolution()?.TenantId;
    }
}
