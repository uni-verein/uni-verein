using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Editions;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class RequiresFeatureAttribute : Attribute, IAsyncResourceFilter
{
    public RequiresFeatureAttribute(Feature feature)
    {
        Feature = feature;
    }

    public Feature Feature { get; }

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        IFeatureGate gate = context.HttpContext.RequestServices.GetRequiredService<IFeatureGate>();
        switch (gate.GetState(Feature))
        {
            case FeatureState.Available:
                await next();
                return;
            case FeatureState.DisabledInDemo:
                context.Result = DisabledInDemoAttribute.CreateForbiddenResult();
                return;
            default:
                context.Result = new Microsoft.AspNetCore.Mvc.NotFoundResult();
                return;
        }
    }
}
