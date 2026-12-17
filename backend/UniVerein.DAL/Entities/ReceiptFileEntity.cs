using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace UniVerein.DAL.Entities;

[Table("ReceiptFiles")]
public class ReceiptFileEntity : TenantScopedEntity
{
    [Column("receipt_id")]
    public Guid ReceiptId { get; set; }

    [ForeignKey("ReceiptId")]
    public required ReceiptEntity Receipt { get; set; }

    [Column("content_type")]
    public required string ContentType { get; set; } = string.Empty;

    [Column("position")]
    public int Position { get; set; }

    [Column("size_bytes")]
    public long? SizeBytes { get; set; }

    [MaxLength(64)]
    [Column("sha256")]
    public string? Sha256 { get; set; }

    [MaxLength(32)]
    [Column("storage_kind")]
    public string? StorageKind { get; set; }

    [MaxLength(512)]
    [Column("storage_key")]
    public string? StorageKey { get; set; }

    [Column("uploaded_at")]
    public DateTimeOffset? UploadedAt { get; set; }
}
