namespace UniVerein.IntegrationTests.Infrastructure;

internal class ReferenceDataSnapshot
{
    public required List<string> CategoryKeys { get; init; }
    public required List<Guid> CategoryIds { get; init; }
    public required bool StudentCategoryResolves { get; init; }
    public required bool AllCategoryResolves { get; init; }
    public required List<Guid> DefaultPlanIds { get; init; }
    public required int IncomeCategoryCount { get; init; }
    public required int ReceiptCategoryCount { get; init; }
}
