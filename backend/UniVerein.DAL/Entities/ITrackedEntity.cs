using System;

namespace UniVerein.DAL.Entities;

public interface ITrackedEntity
{
    Guid Id { get; set; }

    DateTimeOffset CreatedAt { get; set; }

    DateTimeOffset? DeletedAt { get; set; }
}
