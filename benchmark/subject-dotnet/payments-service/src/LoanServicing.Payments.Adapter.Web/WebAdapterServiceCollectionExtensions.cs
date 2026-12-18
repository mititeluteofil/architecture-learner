using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.Payments.Adapter.Web;

public static class WebAdapterServiceCollectionExtensions
{
    /// <summary>Registers the controllers, mapper and Problem Details. The host supplies <c>IReceivePayment</c> and <c>IGetPayment</c>.</summary>
    public static IServiceCollection AddPaymentsWebAdapter(this IServiceCollection services)
    {
        services.AddControllers()
            .AddApplicationPart(typeof(WebAdapterServiceCollectionExtensions).Assembly)
            // Optional fields (applied, excess, rejectionReason, failureReason) are left out, not null.
            .AddJsonOptions(options => options.JsonSerializerOptions.DefaultIgnoreCondition =
                JsonIgnoreCondition.WhenWritingNull)
            .ConfigureApiBehaviorOptions(options =>
                options.InvalidModelStateResponseFactory = context =>
                {
                    var detail = string.Join("; ", context.ModelState
                        .Where(entry => entry.Value is { Errors.Count: > 0 })
                        .SelectMany(entry => entry.Value!.Errors.Select(error =>
                            string.IsNullOrEmpty(entry.Key) ? error.ErrorMessage : $"{entry.Key}: {error.ErrorMessage}")));
                    var problem = ProblemDetailsExceptionHandler.Validation(detail);
                    problem.Instance = context.HttpContext.Request.Path;
                    return new ObjectResult(problem)
                    {
                        StatusCode = StatusCodes.Status400BadRequest,
                        ContentTypes = { "application/problem+json" },
                    };
                });

        services.AddScoped<Api.IPaymentsApiController, PaymentsController>();
        services.AddSingleton<PaymentWebMapper>();

        // Every 400 raised by the framework gets the validation type and code; traceId is not part of the contract.
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            var problem = context.ProblemDetails;
            problem.Extensions.Remove("traceId");
            if (problem.Status == StatusCodes.Status400BadRequest)
            {
                problem.Type = "/problems/validation";
                problem.Extensions["code"] = "validation";
            }
        });
        services.AddExceptionHandler<ProblemDetailsExceptionHandler>();
        return services;
    }
}
