using System;
using Microsoft.Extensions.Configuration;

namespace UniVerein.Api.Security;

public class AccountTokenOptions
{
    public const string PasswordResetLifetimeKey = "Security:PasswordReset:LifetimeMinutes";
    public const string PasswordResetMailIntervalKey = "Security:PasswordReset:MailIntervalSeconds";
    public const string PasswordResetMinimumResponseKey = "Security:PasswordReset:MinimumResponseMilliseconds";
    public const string InvitationLifetimeKey = "Security:Invitation:LifetimeHours";

    public TimeSpan PasswordResetLifetime { get; init; } = TimeSpan.FromHours(1);

    public TimeSpan PasswordResetMailInterval { get; init; } = TimeSpan.FromMinutes(2);

    public TimeSpan PasswordResetMinimumResponse { get; init; } = TimeSpan.FromMilliseconds(400);

    public TimeSpan InvitationLifetime { get; init; } = TimeSpan.FromDays(7);

    public static AccountTokenOptions FromConfiguration(IConfiguration configuration)
    {
        AccountTokenOptions defaults = new();
        return new AccountTokenOptions
        {
            PasswordResetLifetime = TimeSpan.FromMinutes(Positive(configuration.GetValue(PasswordResetLifetimeKey, defaults.PasswordResetLifetime.TotalMinutes), defaults.PasswordResetLifetime.TotalMinutes)),
            PasswordResetMailInterval = TimeSpan.FromSeconds(NotNegative(configuration.GetValue(PasswordResetMailIntervalKey, defaults.PasswordResetMailInterval.TotalSeconds), defaults.PasswordResetMailInterval.TotalSeconds)),
            PasswordResetMinimumResponse = TimeSpan.FromMilliseconds(NotNegative(configuration.GetValue(PasswordResetMinimumResponseKey, defaults.PasswordResetMinimumResponse.TotalMilliseconds), defaults.PasswordResetMinimumResponse.TotalMilliseconds)),
            InvitationLifetime = TimeSpan.FromHours(Positive(configuration.GetValue(InvitationLifetimeKey, defaults.InvitationLifetime.TotalHours), defaults.InvitationLifetime.TotalHours))
        };
    }

    private static double Positive(double value, double fallback)
    {
        return value > 0 ? value : fallback;
    }

    private static double NotNegative(double value, double fallback)
    {
        return value >= 0 ? value : fallback;
    }
}
