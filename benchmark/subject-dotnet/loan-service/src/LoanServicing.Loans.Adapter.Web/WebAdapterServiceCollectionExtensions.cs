using LoanServicing.Loans.Adapter.Web.Idempotency;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LoanServicing.Loans.Adapter.Web;

public static class WebAdapterServiceCollectionExtensions
{
    /// <summary>Registers the controllers, mapper, idempotency and Problem Details. The host supplies <see cref="IIdempotencyStore"/>.</summary>
    public static IServiceCollection AddLoanWebAdapter(this IServiceCollection services)
    {
        services.AddControllers()
            .AddApplicationPart(typeof(WebAdapterServiceCollectionExtensions).Assembly)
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

        services.AddScoped<Api.ILoansApiController, LoansController>();
        services.AddScoped<Api.IDelinquencyRunsApiController, DelinquencyRunsController>();
        services.AddSingleton<LoanWebMapper>();
        services.TryAddSingleton<ITransactionWrapper>(TransactionWrapper.None);
        services.AddSingleton<IdempotentExecutor>();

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
