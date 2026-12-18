using PactNet;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using LoanServicing.Payments.Host;
using Microsoft.AspNetCore.Mvc.Testing;
using PactNet.Matchers;

namespace LoanServicing.SystemTests.Pact;

/// <summary>
/// Consumer side of loan-service's reply contracts (contracts/pact/payments-service-loan-service-messages.json): the
/// Pact message callback plays loan-service, produces each reply onto a real <c>loan.replies.v1</c>, and the real
/// payments-service consumes it. The ids in the contract are fixed, so the saga they refer to is seeded with the
/// same ids.
/// </summary>
public sealed class PaymentsConsumesLoanRepliesContractTest : IAsyncLifetime
{
    private const string PactFile = "payments-service-loan-service-messages.json";
    private static readonly Guid Loan = Guid.Parse("0192f3a0-0000-7000-8000-000000000001");
    private static readonly Guid Saga = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Command = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid Payment = Guid.Parse("33333333-3333-4333-8333-333333333333");

    private static readonly AdminDb Db = SystemTestEnvironment.Admin();
    private WebApplicationFactory<PaymentsServiceApplication>? _payments;
    private HttpClient? _http;

    public Task InitializeAsync()
    {
        _payments = SystemTestEnvironment.StartPaymentsService();
        _http = _payments.CreateClient();

        // A payment of 150 EUR whose command (id 2222...) was sent and is waiting for loan-service.
        // The contract emits the same envelope id every time, so the inbox is emptied as well.
        Db.Execute("TRUNCATE payments.refunds, payments.payment_sagas, payments.payments, payments.inbox CASCADE");
        Db.Execute("""
            INSERT INTO payments.payments (id, loan_id, amount, currency, received_on, idempotency_key,
                                           request_hash, created_at)
            VALUES (@p, @l, 150, 'EUR', '2030-01-15', 'seeded', 'hash', now())
            """, ("p", Payment), ("l", Loan));
        Db.Execute("""
            INSERT INTO payments.payment_sagas (id, payment_id, command_id, state, step, attempts, deadline,
                                                version, created_at, updated_at)
            VALUES (@s, @p, @c, 'AWAITING_LOAN', 'AWAITING_LOAN', 0, now() + interval '1 day', 1, now(), now())
            """, ("s", Saga), ("p", Payment), ("c", Command));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _payments!.DisposeAsync();

    private async Task<JsonObject> AwaitStatus(string status)
    {
        await Eventually.Assert(TimeSpan.FromSeconds(60), () =>
            CurrentPayment().GetAwaiter().GetResult()["status"]!.ToString().Should().Be(status),
            poll: TimeSpan.FromMilliseconds(300));
        return await CurrentPayment();
    }

    private async Task<JsonObject> CurrentPayment() =>
        (await _http!.GetFromJsonAsync<JsonObject>("/v1/payments/" + Payment))!;

    private static PactNet.IMessagePactBuilderV4 NewPact()
    {
        PactFiles.Fresh(PactFile);
        return PactNet.Pact.V4("payments-service", "loan-service", PactFiles.Config()).WithMessageInteractions();
    }

    /// <summary>The loan-service side: the contract's reply is written onto <c>loan.replies.v1</c>.</summary>
    private static void Reply(string description, string type, object data)
    {
        NewPact().ExpectsToReceive(description)
            .WithMetadata("kafka_topic", "loan.replies.v1")
            .WithMetadata("kafka_messageKey", Loan.ToString())
            .WithMetadata("ce_type", type)
            .WithJsonContent(new
            {
                id = Match.Regex("44444444-4444-4444-8444-444444444444", KafkaStub.Uuid),
                source = "/loan-service",
                type,
                subject = Loan.ToString(),
                time = KafkaStub.TimeOf("2030-01-15T10:00:00Z"),
                dataschema = "contracts/messages/" + type["loan.".Length..^3] + ".v1.json",
                data,
            })
            .Verify<JsonElement>(envelope => KafkaStub.Send("loan.replies.v1", envelope).GetAwaiter().GetResult());
        PactFiles.AssertMatchesCommitted(PactFile, description);
    }

    private static void Applied() => Reply("paymentAppliedToLoan", "loan.PaymentAppliedToLoan.v1", new
    {
        sagaId = Saga.ToString(),
        commandId = Command.ToString(),
        paymentId = Payment.ToString(),
        loanId = Loan.ToString(),
        applied = new { amount = "100", currency = "EUR" },
        excess = new { amount = "50", currency = "EUR" },
        on = Match.Regex("2030-01-15", KafkaStub.Date),
    });

    [Fact]
    public async Task AnAppliedReplyWithExcessRefundsTheExcessAndCompletesTheSaga()
    {
        Applied();

        var done = await AwaitStatus("COMPLETED");

        done["applied"]!["amount"]!.ToString().Should().Be("100.00");
        done["excess"]!["amount"]!.ToString().Should().Be("50.00");
        var refund = done["refunds"]!.AsArray().Should().ContainSingle().Subject!;
        refund["cause"]!.ToString().Should().Be("EXCESS");
        refund["amount"]!["amount"]!.ToString().Should().Be("50.00");
    }

    [Fact]
    public async Task ARedeliveredReplyDoesNotRefundTwice()
    {
        Applied();
        await AwaitStatus("COMPLETED");

        // Same contract, same envelope id: Kafka delivering the reply again. The inbox makes it a no-op.
        Applied();

        await Eventually.Assert(TimeSpan.FromSeconds(15), () =>
        {
            Db.Count("SELECT count(*) FROM payments.refunds").Should().Be(1);
            CurrentPayment().GetAwaiter().GetResult()["status"]!.ToString().Should().Be("COMPLETED");
        }, during: TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task ARejectedReplyRefundsTheWholePayment()
    {
        Reply("paymentRejectedByLoan", "loan.PaymentRejectedByLoan.v1", new
        {
            sagaId = Saga.ToString(),
            commandId = Command.ToString(),
            paymentId = Payment.ToString(),
            loanId = Loan.ToString(),
            reason = "LOAN_CLOSED",
        });

        var done = await AwaitStatus("REFUNDED");

        done["rejectionReason"]!.ToString().Should().Be("LOAN_CLOSED");
        var refund = done["refunds"]!.AsArray().Should().ContainSingle().Subject!;
        refund["cause"]!.ToString().Should().Be("REJECTED");
        refund["amount"]!["amount"]!.ToString().Should().Be("150.00");
    }
}
