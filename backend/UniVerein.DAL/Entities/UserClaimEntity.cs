using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;

namespace UniVerein.DAL.Entities;

[Table("UserClaims")]
public class UserClaimEntity : IdentityUserClaim<Guid>, ITenantEntity
{
    [Key]
    [Column("id")]
    public override int Id { get; set; }

    [Column("user_id")]
    public override Guid UserId { get; set; }

    [MaxLength(255)]
    [Column("claim_type")]
    public override string? ClaimType { get; set; }

    [MaxLength(1024)]
    [Column("claim_value")]
    public override string? ClaimValue { get; set; }

    [Column("tenant_id")]
    public Guid TenantId { get; set; }
}
