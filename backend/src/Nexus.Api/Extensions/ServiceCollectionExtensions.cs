using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.OpenApi;
using Nexus.Api.Authorization;
using Nexus.Api.Filters;
using Nexus.Api.Middleware;

namespace Nexus.Api.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApi(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddControllers(options =>
            {
                options.Filters.Add<ValidationFilter>();
                // FluentValidation owns "required", so a missing field gets the same wording as an empty one.
                options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
                // JSON only. [Produces] would do this too, but also relabels problem+json as plain JSON.
                options.OutputFormatters.RemoveType<StringOutputFormatter>();
            })
            .AddJsonOptions(options => ConfigureJson(options.JsonSerializerOptions));

        // The OpenAPI generator reads these options, not the MVC ones above.
        services.ConfigureHttpJsonOptions(options => ConfigureJson(options.SerializerOptions));

        services.AddRouting(options => options.LowercaseUrls = true);

        services.AddJwtAuthentication();
        services.AddAuthorization();
        services.AddRateLimits(configuration);
        services.AddTrustedProxies(configuration);

        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            DescribeBareFailure(context.ProblemDetails);
            context.ProblemDetails.Instance = context.HttpContext.Request.Path;
            context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
        });

        services.AddOpenApi("v1", options => options.AddDocumentTransformer((document, context, _) =>
        {
            document.Info.Title = "NEXUS API";
            document.Info.Description = "Enterprise service management and ticketing.";
            DescribeAuthentication(document, context.DescriptionGroups
                .SelectMany(group => group.Items)
                .Where(item => item.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
                .Select(item => (Path: $"/{item.RelativePath}", Method: item.HttpMethod))
                .ToHashSet());
            return Task.CompletedTask;
        }));

        return services;
    }

    /// <summary>These arrive without an explanation, so the wording for users is added here.</summary>
    private static void DescribeBareFailure(ProblemDetails problem)
    {
        if (problem.Detail is not null)
        {
            return;
        }

        var description = problem.Status switch
        {
            StatusCodes.Status401Unauthorized =>
                ("auth.unauthenticated", "You are not signed in", "Sign in and try again."),
            StatusCodes.Status403Forbidden =>
                ("auth.forbidden", "You do not have access to this", "Ask an administrator if you need it."),
            StatusCodes.Status404NotFound =>
                ("resource.not_found", "Not found", "It may have been deleted, or you may not have access to it."),
            StatusCodes.Status429TooManyRequests =>
                ("request.rate_limited", "Too many attempts", "Wait a minute, then try again."),
            _ => default,
        };

        if (description is ({ } code, { } title, { } detail))
        {
            problem.Title = title;
            problem.Detail = detail;
            problem.Extensions["code"] = code;
        }
    }

    /// <summary>
    /// Behind a reverse proxy every request appears to come from the proxy, and all users would share one
    /// rate limit. Forwarded headers are believed only from addresses listed in configuration, because
    /// anyone can send them.
    /// </summary>
    private static void AddTrustedProxies(this IServiceCollection services, IConfiguration configuration)
    {
        var proxies = configuration.GetSection("ReverseProxy:TrustedAddresses").Get<string[]>() ?? [];

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();

            if (proxies.Length == 0)
            {
                options.ForwardedHeaders = ForwardedHeaders.None;
                return;
            }

            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

            foreach (var proxy in proxies)
            {
                options.KnownProxies.Add(IPAddress.Parse(proxy));
            }
        });
    }

    private static void DescribeAuthentication(OpenApiDocument document, HashSet<(string Path, string? Method)> anonymous)
    {
        const string scheme = "Bearer";

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[scheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Call POST /api/v1/auth/login and paste the accessToken from the response.",
        };

        foreach (var (path, item) in document.Paths)
        {
            foreach (var (method, operation) in item.Operations ?? [])
            {
                if (!anonymous.Contains((path, method.Method)))
                {
                    operation.Security = [new() { [new OpenApiSecuritySchemeReference(scheme, document)] = [] }];
                }
            }
        }
    }

    private static void ConfigureJson(JsonSerializerOptions options)
    {
        // Names only: a number is not in the description of the API, and would pass even if it names nothing.
        options.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));

        // The web defaults also accept "5" for 5, which would document every number as "number or string".
        options.NumberHandling = JsonNumberHandling.Strict;
    }
}
