using System.ComponentModel.DataAnnotations.Schema;
using UniVerein.DAL.Entities.Enums;

namespace UniVerein.DAL.Entities;

[Table("ContributionPlans")]
public class ContributionPlanEntity : TenantScopedEntity
{
    [Column("name")]
    public string Name { get; set; } = "";

    [Column("amount")]
    public decimal Amount { get; set; }

    [Column("interval")]
    public Interval Interval { get; set; } = Interval.YEARLY;

    [Column("is_default")]
    public bool IsDefault { get; set; }
}