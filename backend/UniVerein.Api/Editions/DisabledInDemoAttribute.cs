using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using UniVerein.Api.ApiResults.ErrorResults;
using UniVerein.Api.Exceptions;
using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Editions;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class DisabledInDemoAttribute : Attribute, IAsyncResourceFilter
{
    public static ObjectResult CreateForbiddenResult()
    {
        ForbiddenRequestResult error = new(
            errorMessage: "Not available in the demo.",
            moreInfo: "This function is disabled in the demo version.")
        {
            ErrorCode = ApiErrorCodes.DEMO_MODE_DISABLED
        };
        return new ObjectResult(error) { StatusCode = error.StatusCode };
    }

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        IEditionInfo edition = context.HttpContext.RequestServices.GetRequiredService<IEditionInfo>();
        if (edition.Edition == Edition.DEMO)
        {
            context.Result = CreateForbiddenResult();
            return;
        }

        await next();
    }
}
