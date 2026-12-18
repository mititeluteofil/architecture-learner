using System.Collections.Concurrent;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Error;
using LoanServicing.PaymentsDomain.Model;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Status = LoanServicing.PaymentsApplication.Port.In.IGetPayment.Status;

namespace LoanServicing.PaymentsAdapterWeb.Tests;

/// <summary>
/// Base of the producer tests for <c>contracts/pact/payments-client-payments-service.json</c> (ADR-0025). The web
/// adapter runs for real on Kestrel; the use cases behind it are substitutes that answer the states the contracts
/// describe.
/// </summary>
public abstract class PaymentsHttpContractBase : IDisposable
{
    private static readonly Guid Loan = Guid.Parse("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");
    private static readonly Guid Completed = Guid.Parse("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5c");
    private static readonly Guid Unknown = Guid.Parse("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a99");
    private static readonly Currency Eur = Currency.GetInstance("EUR");

    private readonly IHost _host;

    protected PaymentsHttpContractBase()
    {
        var receivePayment = Substitute.For<IReceivePayment>();
        var getPayment = Substitute.For<IGetPayment>();

        var received = new Payment(PaymentId.NewId(), new LoanId(Loan), EurOf("400.00"), new DateOnly(2030, 1, 10),
            null, null, null);
        receivePayment.Execute(Arg.Any<IReceivePayment.Command>())
            .Returns(new IGetPayment.View(received, Status.AWAITING_LOAN, null));

        var completed = new Payment(new PaymentId(Completed), new LoanId(Loan), EurOf("400.00"),
            new DateOnly(2030, 1, 10), EurOf("350.00"), EurOf("50.00"), null);
        getPayment.Execute(new PaymentId(Completed))
            .Returns(new IGetPayment.View(completed, Status.COMPLETED, EurOf("50.00")));
        getPayment.Execute(new PaymentId(Unknown)).Throws(new PaymentNotFound("Payment not found"));

        _host = new HostBuilder()
            .ConfigureWebHost(web => web
                .UseKestrel()
                .UseUrls("http://127.0.0.1:0")
                .ConfigureServices(services =>
                {
                    services.AddPaymentsWebAdapter();
                    services.AddSingleton(receivePayment);
                    services.AddSingleton(getPayment);
                    services.AddSingleton<IIdempotencyStore>(new MapBackedStore());
                })
                .Configure(app => app.UsePaymentsWebAdapter()))
            .Build();
        _host.Start();
        BaseUrl = _host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!
            .Addresses.First();
    }

    /// <summary>The real bound address (port 0 is resolved once Kestrel has started).</summary>
    protected string BaseUrl { get; }

    private static Money EurOf(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    public void Dispose() => _host.Dispose();

    private sealed class MapBackedStore : IIdempotencyStore
    {
        private readonly ConcurrentDictionary<string, IIdempotencyStore.StoredResponse> _map = new();

        public IIdempotencyStore.StoredResponse ComputeIfAbsent(string key, Func<IIdempotencyStore.StoredResponse> action) =>
            _map.GetOrAdd(key, _ => action());
    }
}
