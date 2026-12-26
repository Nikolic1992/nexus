using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Nexus.Api.Filters;

/// <summary>Runs the FluentValidation validator of each action argument that has one.</summary>
public sealed class ValidationFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        foreach (var argument in context.ActionArguments.Values.OfType<object>())
        {
            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());

            if (context.HttpContext.RequestServices.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var result = await validator.ValidateAsync(
                new ValidationContext<object>(argument), context.HttpContext.RequestAborted);

            foreach (var error in result.Errors)
            {
                context.ModelState.AddModelError(ToJsonPath(error.PropertyName), error.ErrorMessage);
            }
        }

        if (context.ModelState.IsValid)
        {
            await next();
            return;
        }

        // The same factory that reports malformed JSON, so both failures have one shape.
        var controller = (ControllerBase)context.Controller;
        context.Result = controller.ValidationProblem(context.ModelState);
    }

    /// <summary>"Address.PostCode" becomes "address.postCode", the name the client sent.</summary>
    private static string ToJsonPath(string propertyName) =>
        string.Join('.', propertyName.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
}
