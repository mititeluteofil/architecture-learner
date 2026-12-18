using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Application.Testing;
using LoanServicing.PaymentsService.Domain.Error;
using LoanServicing.PaymentsService.Domain.Model;
using LoanServicing.PaymentsService.Domain.Saga;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using PactNet.Verifier;

namespace LoanServicing.PaymentsService.Adapter.Web.Tests.Contract;

/// <summary>
/// Producer side of the HTTP contract of the payments API (ADR-0025): the real controller, advice and idempotency
/// filter on Kestrel, with the use cases stubbed to the states the contract describes. PactNet verifies the
/// committed pact against it. The pact has no provider states, so the stubs are set up once, as in Java's
/// PaymentsHttpContractBase.
/// </summary>
public sealed class PaymentsHttpContractTest
{
    private static readonly Currency Eur = Currency.Of("EUR");
    private static readonly Guid Loan = Guid.Parse("0190a1b2-0000-7000-8000-0000000000c1");
    private static readonly Guid Accepted = Guid.Parse("0190a1b2-0000-7000-8000-0000000000b1");
    private static readonly Guid Known = Guid.Parse("0190a1b2-0000-7000-8000-0000000000b2");
    private static readonly Guid Unknown = Guid.Parse("0190a1b2-0000-7000-8000-0000000000ff");

    [Fact]
    public async Task the_payments_api_satisfies_the_committed_pact()
    {
        var receivePayment = Substitute.For<IReceivePayment>();
        var getPayment = Substitute.For<IGetPayment>();
        receivePayment.Handle(Arg.Any<IReceivePayment.Command>()).Returns(call =>
        {
            var command = call.Arg<IReceivePayment.Command>();
            if (command.Amount.Amount <= 0)
            {
                throw new InvalidPayment("A payment must be positive");
            }

            return new IGetPayment.PaymentView(Accepted, command.LoanId, command.Amount, command.ReceivedOn,
                new SagaState.AwaitingLoan(Guid.NewGuid(), 1, DateTimeOffset.Parse("2026-03-01T10:05:00Z")));
        });
        var hundred = new Money(100.00m, Eur);
        getPayment.Handle(new IGetPayment.Query(Known)).Returns(new IGetPayment.PaymentView(
            Known, Loan, hundred, new DateOnly(2026, 3, 1), new SagaState.Completed(hundred, Money.Zero(Eur))));
        getPayment.Handle(new IGetPayment.Query(Unknown)).Returns(_ => throw new PaymentNotFound(Unknown));

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddPaymentsWebAdapter();
        builder.Services.AddSingleton(receivePayment);
        builder.Services.AddSingleton(getPayment);
        builder.Services.AddSingleton<IIdempotencyStore>(
            new InMemoryIdempotencyStore(MutableClock.At("2026-03-01T10:00:00Z")));
        await using var app = builder.Build();
        app.MapPaymentsWebAdapter();
        await app.StartAsync();
        var address = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First());

        var pact = new FileInfo(Path.Combine(AppContext.BaseDirectory, "pacts", "payments-api-client-payments-service.json"));
        using var verifier = new PactVerifier("payments-service", new PactVerifierConfig());
        verifier
            .WithHttpEndpoint(address)
            .WithFileSource(pact)
            // The pact expects Location on http://localhost; the verifier calls 127.0.0.1.
            .WithCustomHeader("Host", "localhost")
            .Verify();

        await app.StopAsync();
    }
}
