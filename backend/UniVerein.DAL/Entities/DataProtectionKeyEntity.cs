using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace UniVerein.DAL.Entities;

[Table("DataProtectionKeys")]
public class DataProtectionKeyEntity : BaseEntity, IGlobalEntity
{
    [Required]
    [MaxLength(200)]
    [Column("friendly_name")]
    public required string FriendlyName { get; set; }

    [Required]
    [Column("xml")]
    public required string Xml { get; set; }
}
