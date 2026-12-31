using System.Collections.Generic;
using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Editions;

public interface IFeatureGate
{
    FeatureState GetState(Feature feature);

    bool IsAvailable(Feature feature);

    IReadOnlyList<string> GetCapabilities();
}
