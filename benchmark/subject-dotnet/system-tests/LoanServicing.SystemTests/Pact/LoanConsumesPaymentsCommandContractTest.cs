using PactNet;
using System.Text.Json;
using FluentAssertions;
using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Adapter.Persistence;
using LoanServicing.Loans.Domain.Model;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.SystemTests.Pact;

/// <summary>
/// Consumer side of payments-service's command contract (contracts/pact/loan-service-payments-service-messages.json):
/// the Pact message callback plays payments-service and produces <c>ApplyPaymentToLoan</c> onto a real
/// <c>loan.commands.v1</c>; the real loan-service consumes it. The loan in the contract has a fixed id, so that loan
/// is created first.
/// </summary>
public sealed class LoanConsumesPaymentsCommandContractTest : IAsyncLifetime
{
    private const string PactFile = "loan-service-payments-service-messages.json";
    private const string Description = "applyPaymentToLoan";
    private static readonly Guid Loan = Guid.Parse("0192f3a0-0000-7000-8000-000000000001");
    private static readonly Guid Command = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly AdminDb Db = SystemTestEnvironment.Admin();
    private WebApplicationFactory<Program>? _loan;

    public Task InitializeAsync()
    {
        _loan = SystemTestEnvironment.StartLoanService();
        var stubsLoan = Loans.Domain.Model.Loan.Originate(new LoanId(Loan), new BorrowerId(Guid.NewGuid()),
            new Money(1000m, Currency.GetInstance("EUR")), new InterestRate(6m), new Term(12),
            DateOnly.FromDateTime(DateTime.Today).AddMonths(1));
        stubsLoan.Activate(DateOnly.FromDateTime(DateTime.Today));
        _loan.Services.GetRequiredService<TransactionTemplate>().Execute(() =>
            _loan.Services.GetRequiredService<ILoanRepository>().Save(stubsLoan));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _loan!.DisposeAsync();

    private static long RepliesFor(string type) =>
        Db.Count("SELECT count(*) FROM loan.outbox WHERE event_type = @t AND payload->>'commandId' = @c",
            ("t", type), ("c", Command.ToString()));

    [Fact]
    public async Task TheCommandIsAppliedOnceAndAnsweredEvenWhenItIsDeliveredAgain()
    {
        PactFiles.Fresh(PactFile);
        JsonElement sent = default;
        var pact = PactNet.Pact.V4("loan-service", "payments-service", PactFiles.Config()).WithMessageInteractions();
        pact.ExpectsToReceive(Description)
            .WithMetadata("kafka_topic", "loan.commands.v1")
            .WithMetadata("kafka_messageKey", Loan.ToString())
            .WithMetadata("ce_type", "payment.ApplyPaymentToLoan.v1")
            .WithMetadata("contentType", "application/json")
            .WithJsonContent(new
            {
                id = Command.ToString(),
                source = "/payments-service",
                type = "payment.ApplyPaymentToLoan.v1",
                subject = Loan.ToString(),
                time = KafkaStub.TimeOf("2030-01-15T10:00:00Z"),
                dataschema = "contracts/messages/ApplyPaymentToLoan.v1.json",
                data = new
                {
                    sagaId = "11111111-1111-4111-8111-111111111111",
                    commandId = Command.ToString(),
                    paymentId = "33333333-3333-4333-8333-333333333333",
                    loanId = Loan.ToString(),
                    amount = new { amount = "150", currency = "EUR" },
                    receivedOn = "2030-01-15",
                },
            })
            .Verify<JsonElement>(envelope =>
            {
                sent = envelope.Clone();
                KafkaStub.Send("loan.commands.v1", envelope).GetAwaiter().GetResult();
            });
        PactFiles.AssertMatchesCommitted(PactFile, Description);

        await Eventually.Assert(TimeSpan.FromSeconds(60), () =>
            RepliesFor("loan.PaymentAppliedToLoan.v1").Should().Be(1));
        Db.Single<string>("SELECT payload->'applied'->>'amount' FROM loan.outbox WHERE event_type = "
            + "'loan.PaymentAppliedToLoan.v1' AND payload->>'commandId' = @c", ("c", Command.ToString()))
            .Should().Be("150");
        Db.Single<string>("SELECT payload->>'sagaId' FROM loan.outbox WHERE event_type = "
            + "'loan.PaymentAppliedToLoan.v1' AND payload->>'commandId' = @c", ("c", Command.ToString()))
            .Should().Be("11111111-1111-4111-8111-111111111111");
        Db.Count("SELECT count(*) FROM loan.inbox WHERE message_id = @m", ("m", Command)).Should().Be(1);

        // payments-service resends commands with the same id; the second copy must change nothing.
        await KafkaStub.Send("loan.commands.v1", sent);

        await Eventually.Assert(TimeSpan.FromSeconds(15), () =>
        {
            RepliesFor("loan.PaymentAppliedToLoan.v1").Should().Be(1);
            Db.Count("SELECT count(*) FROM loan.outbox WHERE event_type = 'loan.PaymentApplied.v1' "
                + "AND aggregate_id = @l", ("l", Loan)).Should().Be(1);
        }, during: TimeSpan.FromSeconds(3));
    }
}
