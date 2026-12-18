using LoanServicing.PaymentsAdapterWeb.Generated;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsAdapterWeb;

/// <summary>Entry points for the host: <c>AddPaymentsWebAdapter</c> in the services, <c>UsePaymentsWebAdapter</c> in the pipeline.</summary>
public static class WebAdapterExtensions
{
    /// <summary>
    /// Adds the controllers, the error mapping and the binding rules. The host must also register the ports the
    /// controllers use: the use cases and <see cref="PaymentsApplication.Port.Out.IIdempotencyStore"/>.
    /// </summary>
    public static IServiceCollection AddPaymentsWebAdapter(this IServiceCollection services)
    {
        services.AddSingleton<IdempotentExecution>();
        services.AddSingleton<ProblemDetailsAdvice>();
        services
            .AddControllers(options =>
            {
                options.Filters.Add<ContractFilter>();
                options.Filters.Add<InvalidRequestFilter>();
                options.Filters.AddService<ProblemDetailsAdvice>();
                options.ModelBinderProviders.Insert(0, new IdempotencyKeyBinderProvider());
                options.ModelBinderProviders.Insert(0, new PathUuidBinderProvider());
                options.InputFormatters.Clear();
                options.InputFormatters.Add(new PaymentsJsonInputFormatter());
            })
            .AddApplicationPart(typeof(PaymentsController).Assembly);
        return services;
    }

    /// <summary>
    /// Adds the pipeline: a 500 problem for what escapes the controllers, problems for the 404 and 405 that routing
    /// answers without a body, then the controllers. <paramref name="mapEndpoints"/> adds the host's own endpoints.
    /// </summary>
    public static IApplicationBuilder UsePaymentsWebAdapter(this IApplicationBuilder app, Action<IEndpointRouteBuilder>? mapEndpoints = null)
    {
        app.UseExceptionHandler(errors => errors.Run(context =>
        {
            var advice = context.RequestServices.GetRequiredService<ProblemDetailsAdvice>();
            Exception error = context.Features.Get<IExceptionHandlerFeature>()?.Error
                ?? new InvalidOperationException("No exception was captured");
            return advice.Unexpected(error).WriteAsync(context);
        }));
        app.UseStatusCodePages(WriteStatusPage);
        app.UseRouting();
        app.UseEndpoints(endpoints =>
        {
            endpoints.MapControllers();
            mapEndpoints?.Invoke(endpoints);
        });
        return app;
    }

    private static Task WriteStatusPage(StatusCodeContext context)
    {
        HttpContext http = context.HttpContext;
        string method = http.Request.Method;
        switch (http.Response.StatusCode)
        {
            case StatusCodes.Status404NotFound:
                return ContractFilter.Unmatched(method, http.Request.Path.Value ?? string.Empty).WriteAsync(http);
            case StatusCodes.Status405MethodNotAllowed:
                string allow = http.Response.Headers.Allow.ToString();
                return ContractFilter.MethodNotAllowed(method, allow).WriteAsync(http);
            default:
                return Task.CompletedTask;
        }
    }
}
