using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;
using UniVerein.DAL.Entities.Enums;

namespace UniVerein.DAL.Entities;

[Table("Users")]
public class UserEntity : IdentityUser<Guid>, ITenantEntity, ITrackedEntity
{
    [Key]
    [Column("id")]
    public override Guid Id { get; set; }

    [Column("tenant_id")]
    public Guid TenantId { get; set; }

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; }

    [Column("deleted_at")]
    public DateTimeOffset? DeletedAt { get; set; }

    [NotMapped]
    public override string? UserName
    {
        get => Username;
        set => Username = value ?? string.Empty;
    }

    [MaxLength(100)]
    [Column("normalized_user_name")]
    public override string? NormalizedUserName { get; set; }

    [Column("email")]
    public override string? Email { get; set; }

    [MaxLength(100)]
    [Column("normalized_email")]
    public override string? NormalizedEmail { get; set; }

    [Required]
    [MaxLength(255)]
    [Column("password_hash")]
    public override string? PasswordHash { get; set; }

    [MaxLength(64)]
    [Column("security_stamp")]
    public override string? SecurityStamp { get; set; }

    [MaxLength(64)]
    [Column("concurrency_stamp")]
    public override string? ConcurrencyStamp { get; set; }

    [Required]
    [MaxLength(50)]
    [Column("username")]
    public string Username { get; set; } = string.Empty;

    [Column("role")]
    public UserRole Role { get; set; } = UserRole.ADMIN;

    [Column("failed_attempts")]
    public int FailedAttempts { get; set; } = 0;

    [Column("blocking_login_timeout")]
    public DateTimeOffset? BlockingLoginTimeout { get; set; }

    [Column("last_failed_login_attempt")]
    public DateTimeOffset? LastFailedLoginAttempt { get; set; }

    [Column("totp_secret")]
    public string? TotpSecret { get; set; }

    [Column("totp_enabled")]
    public bool TotpEnabled { get; set; }

    [Column("totp_last_used_step")]
    public long? TotpLastUsedStep { get; set; }

    [Column("session_version")]
    public int SessionVersion { get; set; }
}
