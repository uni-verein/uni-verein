using System;

namespace UniVerein.DAL.Data;

public interface ITenantContext
{
    Guid TenantId { get; }
}
