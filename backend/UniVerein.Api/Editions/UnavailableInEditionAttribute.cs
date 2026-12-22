using System;
using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Editions;

[AttributeUsage(AttributeTargets.Class)]
public class UnavailableInEditionAttribute : Attribute
{
    public UnavailableInEditionAttribute(Edition edition)
    {
        Edition = edition;
    }

    public Edition Edition { get; }
}
