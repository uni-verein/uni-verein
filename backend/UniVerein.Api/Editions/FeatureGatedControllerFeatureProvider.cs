using System.Collections.Generic;
using System.Reflection;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Editions;

public class FeatureGatedControllerFeatureProvider : IApplicationFeatureProvider<ControllerFeature>
{
    private readonly IFeatureGate _gate;

    public FeatureGatedControllerFeatureProvider(IFeatureGate gate)
    {
        _gate = gate;
    }

    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        for (int i = feature.Controllers.Count - 1; i >= 0; i--)
        {
            RequiresFeatureAttribute? requirement = feature.Controllers[i].GetCustomAttribute<RequiresFeatureAttribute>(inherit: true);
            if (requirement != null && _gate.GetState(requirement.Feature) == FeatureState.Unavailable)
                feature.Controllers.RemoveAt(i);
        }
    }
}
