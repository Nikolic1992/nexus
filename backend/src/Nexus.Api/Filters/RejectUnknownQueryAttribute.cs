using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Nexus.Api.Filters;

/// <summary>
/// Answers 400 when the address contains a parameter that the action does not know. Ignoring a misspelt
/// filter would return more records than the caller asked for, without telling them.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RejectUnknownQueryAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var known = context.ActionDescriptor.Parameters
            .OfType<ControllerParameterDescriptor>()
            .Where(p => p.ParameterInfo.IsDefined(typeof(FromQueryAttribute), inherit: false))
            .SelectMany(p => p.ParameterType.GetProperties().Where(property => property.CanWrite))
            .Select(property => JsonNamingPolicy.CamelCase.ConvertName(property.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var name in context.HttpContext.Request.Query.Keys.Where(name => !known.Contains(name)))
        {
            context.ModelState.AddModelError(name, "Unknown parameter.");
        }

        if (!context.ModelState.IsValid)
        {
            context.Result = ((ControllerBase)context.Controller).ValidationProblem(context.ModelState);
        }
    }
}
