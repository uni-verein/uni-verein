using System.Collections.Generic;

namespace UniVerein.Api.Services.Receipts;

public record ReceiptFileOrphanCheckResult(IReadOnlyList<string> MissingFileIds, IReadOnlyList<string> OrphanStorageKeys);
