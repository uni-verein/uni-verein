using Xunit;

namespace UniVerein.Testing;

public static class TenantIsolationChecks
{
    public const string ForeignIds = "foreign-ids-are-not-found-and-stay-untouched";
    public const string Lists = "lists-show-nothing-of-the-other-tenant";
    public const string AuditLog = "audit-log-is-separated";
    public const string Receipts = "receipts-of-another-tenant-are-not-retrievable";
    public const string Hub = "hub-connections-belong-to-their-tenant";

    public static TheoryData<string> All => [ForeignIds, Lists, AuditLog, Receipts, Hub];
}
