using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Model;
using LoanServicing.Payments.Host;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.SystemTests;

/// <summary>
/// The saga across both services, as separate hosts in one process over one Postgres (two schemas, two users)
/// and one Kafka: the three paths of the plan, and the loan-service restart that must not apply a payment twice.
/// </summary>
[TestCaseOrderer(OrderedByAttributeOrderer.TypeName, OrderedByAttributeOrderer.AssemblyName)]
public sealed class PaymentSagaIntegrationTest : IAsyncLifetime
{
    private static readonly Currency Eur = Currency.GetInstance("EUR");
    private static readonly TimeSpan Slow = TimeSpan.FromSeconds(90);

    // The tests share the two services and run in order (the last one stops and restarts loan-service).
    private static WebApplicationFactory<Program>? _loanService;
    private static WebApplicationFactory<PaymentsServiceApplication>? _paymentsService;
    private static HttpClient? _payments;
    private static readonly AdminDb Db = SystemTestEnvironment.Admin();
    private static int _remaining = 6;

    private static WebApplicationFactory<Program> LoanService => _loanService!;

    public Task InitializeAsync()
    {
        if (_paymentsService is null)
        {
            _loanService = SystemTestEnvironment.StartLoanService();
            _paymentsService = SystemTestEnvironment.StartPaymentsService();
            _payments = _paymentsService.CreateClient();
        }

        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (Interlocked.Decrement(ref _remaining) == 0)
        {
            await _paymentsService!.DisposeAsync();
            await _loanService!.DisposeAsync();
        }
    }

    // ---- helpers -------------------------------------------------------------------------------------------

    private static Money EurOf(string amount) => new(decimal.Parse(amount, CultureInfo.InvariantCulture), Eur);

    /// <summary>An active 12-month loan of <paramref name="principal"/> EUR, created through loan-service's own use cases.</summary>
    private static LoanId ActiveLoan(string principal)
    {
        var id = LoanService.Services.GetRequiredService<IOriginateLoan>().Originate(new IOriginateLoan.Command(
            new BorrowerId(Guid.NewGuid()), EurOf(principal), new InterestRate(6m), new Term(12),
            DateOnly.FromDateTime(DateTime.Today).AddMonths(1)));
        LoanService.Services.GetRequiredService<IActivateLoan>().Activate(new IActivateLoan.Command(id));
        return id;
    }

    private static Loan LoanOf(LoanId id) =>
        LoanService.Services.GetRequiredService<IGetLoan>().Get(new IGetLoan.Query(id));

    private static decimal Balance(LoanId id) => LoanOf(id).OutstandingBalance.Amount;

    /// <summary>Interest and principal over the whole schedule: what it takes to pay the loan off.</summary>
    private static decimal TotalDue(LoanId id) =>
        LoanOf(id).Schedule.Installments.Sum(i => i.PrincipalDue.Amount + i.InterestDue.Amount);

    /// <summary>What the loan has taken so far, interest and principal: a payment applied twice would show up here.</summary>
    private static decimal TotalPaid(LoanId id) =>
        LoanOf(id).Schedule.Installments.Sum(i => i.PrincipalPaid.Amount + i.InterestPaid.Amount);

    private static async Task<JsonObject> Pay(object loanId, string amount, string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/payments")
        {
            Content = JsonContent.Create(new
            {
                loanId = loanId.ToString(),
                amount = new { amount, currency = "EUR" },
                receivedOn = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            }),
        };
        request.Headers.Add("Idempotency-Key", key);
        var response = await _payments!.SendAsync(request);
        ((int)response.StatusCode).Should().Be(202);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static async Task<JsonObject> Payment(object id) =>
        (await _payments!.GetFromJsonAsync<JsonObject>("/v1/payments/" + id))!;

    private static async Task<JsonObject> AwaitStatus(object paymentId, string status)
    {
        var last = "";
        await Eventually.Assert(Slow, () =>
        {
            last = Payment(paymentId).GetAwaiter().GetResult()["status"]!.ToString();
            last.Should().Be(status);
        }, poll: TimeSpan.FromMilliseconds(300));
        return await Payment(paymentId);
    }

    private static string AmountOf(JsonNode? money) => money!["amount"]!.ToString();

    private static Guid CommandOf(object paymentId) =>
        Db.Single<Guid>("SELECT command_id FROM payments.payment_sagas WHERE payment_id = @p",
            ("p", Guid.Parse(paymentId.ToString()!)));

    private static List<string> PaymentEventTypes(object paymentId) =>
        Db.Query("SELECT event_type FROM payments.outbox WHERE topic = 'payment.events.v1' "
            + "AND payload->'data'->>'paymentId' = @p ORDER BY occurred_at", r => r.GetString(0),
            ("p", paymentId.ToString()!));

    // ---- the three paths -----------------------------------------------------------------------------------

    [Fact]
    [Order(1)]
    public async Task AnExactPaymentIsAppliedToTheLoanAndTheSagaCompletes()
    {
        var loan = ActiveLoan("1000");

        var accepted = await Pay(loan, "100.00", "happy-" + loan);
        accepted["status"]!.ToString().Should().Be("AWAITING_LOAN");
        var done = await AwaitStatus(accepted["id"]!, "COMPLETED");

        AmountOf(done["applied"]).Should().Be("100.00");
        AmountOf(done["excess"]).Should().Be("0.00");
        done["refunds"]!.AsArray().Should().BeEmpty();
        TotalPaid(loan).Should().Be(100m);
        Db.Count("SELECT count(*) FROM payments.outbox WHERE event_type = 'payment.PaymentCompleted.v1' "
            + "AND payload->'data'->>'paymentId' = @p", ("p", accepted["id"]!.ToString())).Should().Be(1);
        // payments-service learned the loan's currency and state from loan.events.v1 (ADR-0022).
        await Eventually.Assert(Slow, () => Db.SingleOrDefault<string>(
                "SELECT currency || '/' || state FROM payments.loan_view WHERE loan_id = @l", ("l", loan.Value))
            .Should().Be("EUR/ACTIVE"));
    }

    [Fact]
    [Order(2)]
    public async Task AnOverpaymentAppliesWhatTheLoanOwesAndRefundsTheExcess()
    {
        var loan = ActiveLoan("100");
        var owed = TotalDue(loan);
        var excess = 50.00m;
        var paid = (owed + excess).ToString("F2", CultureInfo.InvariantCulture);

        var accepted = await Pay(loan, paid, "over-" + loan);
        var done = await AwaitStatus(accepted["id"]!, "COMPLETED");

        decimal.Parse(AmountOf(done["applied"]), CultureInfo.InvariantCulture).Should().Be(owed);
        decimal.Parse(AmountOf(done["excess"]), CultureInfo.InvariantCulture).Should().Be(excess);
        var refund = done["refunds"]!.AsArray().Should().ContainSingle().Subject!;
        refund["cause"]!.ToString().Should().Be("EXCESS");
        refund["status"]!.ToString().Should().Be("ISSUED");
        decimal.Parse(AmountOf(refund["amount"]), CultureInfo.InvariantCulture).Should().Be(excess);
        Balance(loan).Should().Be(0m);
        TotalPaid(loan).Should().Be(owed);
        PaymentEventTypes(accepted["id"]!)
            .Should().Equal("payment.RefundIssued.v1", "payment.PaymentCompleted.v1");
    }

    [Fact]
    [Order(3)]
    public async Task APaymentForALoanThatDoesNotExistIsRejectedAndRefundedInFull()
    {
        var accepted = await Pay(LoanId.NewId(), "75.00", "unknown-" + Guid.NewGuid());

        var done = await AwaitStatus(accepted["id"]!, "REFUNDED");

        done["rejectionReason"]!.ToString().Should().Be("NOT_FOUND");
        var refund = done["refunds"]!.AsArray().Should().ContainSingle().Subject!;
        refund["cause"]!.ToString().Should().Be("REJECTED");
        refund["status"]!.ToString().Should().Be("ISSUED");
        AmountOf(refund["amount"]).Should().Be("75.00");
        PaymentEventTypes(accepted["id"]!)
            .Should().Equal("payment.RefundIssued.v1", "payment.PaymentRefunded.v1");
    }

    [Fact]
    [Order(4)]
    public async Task APaymentForAPaidOffLoanIsRefundedBecauseTheLoanIsClosed()
    {
        var loan = ActiveLoan("100");
        var owed = TotalDue(loan).ToString("F2", CultureInfo.InvariantCulture);
        await AwaitStatus((await Pay(loan, owed, "payoff-" + loan))["id"]!, "COMPLETED");

        var second = await Pay(loan, "10.00", "again-" + loan);
        var done = await AwaitStatus(second["id"]!, "REFUNDED");

        done["rejectionReason"]!.ToString().Should().Be("LOAN_CLOSED");
        Balance(loan).Should().Be(0m);
    }

    [Fact]
    [Order(5)]
    public async Task ReplayingTheKeyOfAPaymentDoesNotStartASecondSaga()
    {
        var loan = ActiveLoan("1000");
        var first = await Pay(loan, "20.00", "replay-" + loan);
        var second = await Pay(loan, "20.00", "replay-" + loan);

        second["id"]!.ToString().Should().Be(first["id"]!.ToString());
        await AwaitStatus(first["id"]!, "COMPLETED");
        Db.Count("SELECT count(*) FROM payments.payment_sagas s JOIN payments.payments p ON p.id = s.payment_id "
            + "WHERE p.loan_id = @l", ("l", loan.Value)).Should().Be(1);
        Db.Count("SELECT count(*) FROM loan.outbox WHERE event_type = 'loan.PaymentApplied.v1' "
            + "AND aggregate_id = @l", ("l", loan.Value)).Should().Be(1);
    }

    // ---- loan-service goes away mid-saga -------------------------------------------------------------------

    [Fact]
    [Order(6)]
    public async Task WhenLoanServiceIsDownTheSweeperResendsAndThePaymentIsAppliedExactlyOnce()
    {
        var loan = ActiveLoan("1000");
        await LoanService.DisposeAsync();

        var accepted = await Pay(loan, "100.00", "restart-" + loan);
        var paymentId = accepted["id"]!;
        var command = CommandOf(paymentId);
        var sagaId = Db.Single<Guid>("SELECT id FROM payments.payment_sagas WHERE payment_id = @p",
            ("p", Guid.Parse(paymentId.ToString()))).ToString();

        // Nobody answers, so the sweeper sends the same command again (same envelope id) at least twice.
        await Eventually.Assert(Slow, () => Db.Count("SELECT count(*) FROM payments.outbox "
            + "WHERE event_type = 'payment.ApplyPaymentToLoan.v1' AND payload->'data'->>'sagaId' = @s "
            + "AND published_at IS NOT NULL", ("s", sagaId)).Should().BeGreaterThanOrEqualTo(3));
        (await Payment(paymentId))["status"]!.ToString().Should().Be("AWAITING_LOAN");
        Db.Query("SELECT DISTINCT payload->>'id' FROM payments.outbox "
                + "WHERE event_type = 'payment.ApplyPaymentToLoan.v1' AND payload->'data'->>'sagaId' = @s",
                r => r.GetString(0), ("s", sagaId))
            .Should().Equal(command.ToString());

        _loanService = SystemTestEnvironment.StartLoanService();
        await AwaitStatus(paymentId, "COMPLETED");

        TotalPaid(loan).Should().Be(100m, "applied once, not once per copy of the command");
        Db.Count("SELECT count(*) FROM loan.inbox WHERE message_id = @c", ("c", command)).Should().Be(1);
        Db.Count("SELECT count(*) FROM loan.outbox WHERE event_type = 'loan.PaymentApplied.v1' "
            + "AND aggregate_id = @l", ("l", loan.Value)).Should().Be(1);
        Db.Count("SELECT count(*) FROM loan.outbox WHERE event_type = 'loan.PaymentAppliedToLoan.v1' "
            + "AND payload->>'commandId' = @c", ("c", command.ToString())).Should().Be(1);
        Db.Count("SELECT count(*) FROM payments.outbox WHERE event_type = 'payment.PaymentCompleted.v1' "
            + "AND payload->'data'->>'paymentId' = @p", ("p", paymentId.ToString())).Should().Be(1);
        (await Payment(paymentId))["status"]!.ToString().Should().Be("COMPLETED");
    }
}
