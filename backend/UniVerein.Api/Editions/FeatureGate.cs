using System;
using System.Collections.Generic;
using System.Linq;
using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Editions;

public class FeatureGate : IFeatureGate
{
    private readonly IEditionInfo _edition;

    public FeatureGate(IEditionInfo edition)
    {
        _edition = edition;
    }

    public FeatureState GetState(Feature feature)
    {
        return _edition.Edition switch
        {
            Edition.Demo when feature == Feature.Backup => FeatureState.DisabledInDemo,
            Edition.Managed when feature is Feature.Backup or Feature.VersionCheck => FeatureState.Unavailable,
            _ => FeatureState.Available
        };
    }

    public bool IsAvailable(Feature feature)
    {
        return GetState(feature) == FeatureState.Available;
    }

    public IReadOnlyList<string> GetCapabilities()
    {
        return Enum.GetValues<Feature>()
            .Where(feature => GetState(feature) != FeatureState.Unavailable)
            .Select(feature => feature.ToCapabilityName())
            .ToList();
    }
}
