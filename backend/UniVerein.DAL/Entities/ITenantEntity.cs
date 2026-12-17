using System;

namespace UniVerein.DAL.Entities;

public interface ITenantEntity
{
    Guid TenantId { get; set; }
}
