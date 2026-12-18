using LoanServicing.PaymentsService.Adapter.Web.Generated;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.PaymentsService.Adapter.Web;

public static class PaymentsWebAdapterServiceCollectionExtensions
{
    /// <summary>
    /// Registers the generated controllers, Problem Details, JSON rules and the controller implementation.
    /// The host must register <c>IReceivePayment</c>, <c>IGetPayment</c> and an <c>IIdempotencyStore</c>.
    /// </summary>
    public static IServiceCollection AddPaymentsWebAdapter(this IServiceCollection services)
    {
        services.AddControllers(options => options.Filters.Add<ProblemDetailsAdvice>())
            .AddApplicationPart(typeof(ApiControllerBase).Assembly)
            .AddJsonOptions(options => WebJsonConfiguration.Apply(options.JsonSerializerOptions))
            .ConfigureApiBehaviorOptions(options =>
                options.InvalidModelStateResponseFactory = ProblemDetailsAdvice.InvalidModelState);
        services.AddHttpContextAccessor();
        services.AddSingleton<PaymentDtoMapper>();
        services.AddScoped<IdempotentRequests>();
        services.AddScoped<IPaymentsApiController, PaymentsController>();
        return services;
    }

    public static IEndpointConventionBuilder MapPaymentsWebAdapter(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapControllers();
}
