using System;

namespace UniVerein.Api.Storage;

public readonly record struct FileKey(Guid TenantId, Guid FileId);
