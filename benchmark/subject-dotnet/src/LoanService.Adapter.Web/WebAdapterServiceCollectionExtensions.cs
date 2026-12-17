using LoanServicing.LoanService.Adapter.Web.Generated;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanService.Adapter.Web;

public static class WebAdapterServiceCollectionExtensions
{
    /// <summary>
    /// Registers the generated controllers, Problem Details, JSON rules and the controller implementations.
    /// The host must register the six use-case ports and an <c>IIdempotencyStore</c>.
    /// </summary>
    public static IServiceCollection AddLoanWebAdapter(this IServiceCollection services)
    {
        services.AddControllers(options => options.Filters.Add<ProblemDetailsAdvice>())
            .AddApplicationPart(typeof(ApiControllerBase).Assembly)
            .AddJsonOptions(options => WebJsonConfiguration.Apply(options.JsonSerializerOptions))
            .ConfigureApiBehaviorOptions(options =>
                options.InvalidModelStateResponseFactory = ProblemDetailsAdvice.InvalidModelState);
        services.AddHttpContextAccessor();
        services.AddSingleton<LoanDtoMapper>();
        services.AddScoped<IdempotentRequests>();
        services.AddScoped<ILoansApiController, LoansController>();
        services.AddScoped<IPaymentsApiController, PaymentsController>();
        services.AddScoped<IDelinquencyRunsApiController, DelinquencyRunsController>();
        return services;
    }

    public static IEndpointConventionBuilder MapLoanWebAdapter(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapControllers();
}
