using System.Collections.Generic;
using System.Reflection;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Editions;

public class FeatureGatedControllerFeatureProvider : IApplicationFeatureProvider<ControllerFeature>
{
    private readonly IFeatureGate _gate;
    private readonly IEditionInfo _edition;

    public FeatureGatedControllerFeatureProvider(IFeatureGate gate, IEditionInfo edition)
    {
        _gate = gate;
        _edition = edition;
    }

    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        for (int i = feature.Controllers.Count - 1; i >= 0; i--)
        {
            RequiresFeatureAttribute? requirement = feature.Controllers[i].GetCustomAttribute<RequiresFeatureAttribute>(inherit: true);
            UnavailableInEditionAttribute? exclusion = feature.Controllers[i].GetCustomAttribute<UnavailableInEditionAttribute>(inherit: true);
            if ((requirement != null && _gate.GetState(requirement.Feature) == FeatureState.UNAVAILABLE) ||
                (exclusion != null && exclusion.Edition == _edition.Edition))
                feature.Controllers.RemoveAt(i);
        }
    }
}
