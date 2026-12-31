using System;
using System.Collections.Generic;
using System.Linq;
using UniVerein.Api.Hosting;
using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Editions;

public class FeatureGate : IFeatureGate
{
    private readonly IEditionInfo _edition;

    private readonly UniVereinOptions? _options;

    public FeatureGate(IEditionInfo edition, UniVereinOptions? options = null)
    {
        _edition = edition;
        _options = options;
    }

    public FeatureState GetState(Feature feature)
    {
        if (_options?.DisabledFeatures.Contains(feature) == true)
            return FeatureState.UNAVAILABLE;

        return _edition.Edition switch
        {
            Edition.DEMO when feature == Feature.BACKUP => FeatureState.DISABLED_IN_DEMO,
            Edition.MANAGED when feature is Feature.BACKUP or Feature.VERSION_CHECK => FeatureState.UNAVAILABLE,
            _ => FeatureState.AVAILABLE
        };
    }

    public bool IsAvailable(Feature feature)
    {
        return GetState(feature) == FeatureState.AVAILABLE;
    }

    public IReadOnlyList<string> GetCapabilities()
    {
        return Enum.GetValues<Feature>()
            .Where(feature => GetState(feature) != FeatureState.UNAVAILABLE)
            .Select(feature => feature.ToCapabilityName())
            .ToList();
    }
}
