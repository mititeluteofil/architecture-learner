using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Domain.Model;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.Payments.Host.Tests;

/// <summary>The service over HTTP and a real Postgres, with the loan-service side played by calling the reply use case.</summary>
public sealed class PaymentsServiceEndToEndTest : IClassFixture<PaymentsServiceFactory>
{
    private static readonly Currency Eur = Currency.GetInstance("EUR");

    private readonly PaymentsServiceFactory _factory;
    private readonly HttpClient _http;
    private readonly IHandleLoanReply _replies;
    private readonly IIssueRefunds _refundWorker;
    private readonly ISweepSagas _sweeper;

    public PaymentsServiceEndToEndTest(PaymentsServiceFactory factory)
    {
        _factory = factory;
        _http = factory.CreateClient();
        _replies = factory.Services.GetRequiredService<IHandleLoanReply>();
        _refundWorker = factory.Services.GetRequiredService<IIssueRefunds>();
        _sweeper = factory.Services.GetRequiredService<ISweepSagas>();
    }

    private static Money EurOf(string amount) => new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    private static string LoanFor(string key) => new Guid(MD5.HashData(Encoding.UTF8.GetBytes(key))).ToString();

    /// <summary>The same key always means the same loan, so a replay is a replay.</summary>
    private Task<HttpResponseMessage> Post(string key, string amount)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/payments")
        {
            Content = JsonContent.Create(new
            {
                loanId = LoanFor(key),
                amount = new { amount, currency = "EUR" },
                receivedOn = "2030-01-15",
            }),
        };
        request.Headers.Add("Idempotency-Key", key);
        return _http.SendAsync(request);
    }

    private static async Task<JsonObject> Body(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonObject>())!;

    private async Task<JsonObject> Get(string id) => await Body(await _http.GetAsync("/v1/payments/" + id));

    private Guid SagaOf(string paymentId) => _factory.Db.QuerySingleOrDefault(
        "SELECT id FROM payment_sagas WHERE payment_id = @p", r => r.GetGuid(0), ("p", Guid.Parse(paymentId)));

    private Guid CommandOf(Guid saga) => _factory.Db.QuerySingleOrDefault(
        "SELECT command_id FROM payment_sagas WHERE id = @s", r => r.GetGuid(0), ("s", saga));

    [Fact]
    public async Task ReceivingAPaymentStoresItAndQueuesTheCommandInTheOutbox()
    {
        var response = await Post("e2e-receive", "150.00");

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var body = await Body(response);
        var id = body["id"]!.GetValue<string>();
        response.Headers.Location!.OriginalString.Should().Be("/v1/payments/" + id);
        body["status"]!.GetValue<string>().Should().Be("AWAITING_LOAN");
        var saga = SagaOf(id);
        var command = CommandOf(saga);
        var outbox = _factory.Db.Query(
            "SELECT topic, message_key, event_type, payload->>'id' FROM outbox WHERE payload->'data'->>'sagaId' = @saga",
            r => new[] { r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3) },
            ("saga", saga.ToString()));
        outbox.Should().ContainSingle().Which.Should().Equal("loan.commands.v1", body["loanId"]!.GetValue<string>(),
            "payment.ApplyPaymentToLoan.v1", command.ToString());
    }

    [Fact]
    public async Task ReplayingAKeyReturnsTheSamePaymentAndAnotherBodyIsRefused()
    {
        var first = await Body(await Post("e2e-replay", "10.00"));
        var secondResponse = await Post("e2e-replay", "10.00");

        secondResponse.StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await Body(secondResponse))["id"]!.GetValue<string>().Should().Be(first["id"]!.GetValue<string>());
        _factory.Db.QuerySingleOrDefault("SELECT count(*) FROM payments WHERE idempotency_key = 'e2e-replay'",
            r => r.GetInt64(0)).Should().Be(1);

        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/payments")
        {
            Content = JsonContent.Create(new
            {
                loanId = LoanFor("e2e-replay"),
                amount = new { amount = "99.00", currency = "EUR" },
                receivedOn = "2030-01-15",
            }),
        };
        request.Headers.Add("Idempotency-Key", "e2e-replay");
        var other = await _http.SendAsync(request);
        other.StatusCode.Should().Be((HttpStatusCode)422);
        (await Body(other))["code"]!.GetValue<string>().Should().Be("idempotency-conflict");
    }

    [Fact]
    public async Task AnOverpaymentIsRefundedAndCompletesAndTheEventsAreInTheOutbox()
    {
        var id = (await Body(await Post("e2e-over", "150.00")))["id"]!.GetValue<string>();
        var saga = SagaOf(id);

        _replies.Handle(new IHandleLoanReply.Applied(new SagaId(saga), new CommandId(CommandOf(saga)), EurOf("100"),
            EurOf("50")));
        (await Get(id))["status"]!.GetValue<string>().Should().Be("REFUND_PENDING");

        _refundWorker.IssuePending().Should().BeGreaterThanOrEqualTo(1);

        var done = await Get(id);
        done["status"]!.GetValue<string>().Should().Be("COMPLETED");
        var refund = done["refunds"]!.AsArray().Should().ContainSingle().Which!;
        refund["cause"]!.GetValue<string>().Should().Be("EXCESS");
        refund["status"]!.GetValue<string>().Should().Be("ISSUED");
        var events = _factory.Db.Query("""
            SELECT event_type FROM outbox WHERE topic = 'payment.events.v1' AND payload->'data'->>'paymentId' = @p
             ORDER BY occurred_at
            """, r => r.GetString(0), ("p", id));
        events.Should().Equal("payment.RefundIssued.v1", "payment.PaymentCompleted.v1");
    }

    [Fact]
    public async Task ARejectionRefundsTheWholePayment()
    {
        var id = (await Body(await Post("e2e-reject", "40.00")))["id"]!.GetValue<string>();
        var saga = SagaOf(id);

        _replies.Handle(new IHandleLoanReply.Rejected(new SagaId(saga), new CommandId(CommandOf(saga)),
            RejectionReason.NOT_FOUND));
        _refundWorker.IssuePending();

        var done = await Get(id);
        done["status"]!.GetValue<string>().Should().Be("REFUNDED");
        done["rejectionReason"]!.GetValue<string>().Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task TheSweeperLeavesFreshSagasAlone()
    {
        await Post("e2e-sweep", "5.00");

        _sweeper.Sweep().Should().Be(0);
    }

    [Fact]
    public async Task AnUnknownPaymentIs404()
    {
        var response = await _http.GetAsync("/v1/payments/" + Guid.NewGuid());

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Body(response))["code"]!.GetValue<string>().Should().Be("payment-not-found");
    }

    [Fact]
    public void TheTablesLiveInThePaymentsSchemaOnly()
    {
        var db = _factory.Db;

        db.QuerySingleOrDefault("SELECT current_schema()", r => r.GetString(0)).Should().Be("payments");
        db.Query("""
            SELECT table_name FROM information_schema.tables
             WHERE table_schema = 'payments' AND table_name IN
                   ('payments', 'payment_sagas', 'refunds', 'outbox', 'inbox', 'loan_view')
            """, r => r.GetString(0)).Should().HaveCount(6);
        db.QuerySingleOrDefault("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public'",
            r => r.GetInt64(0)).Should().Be(0);
    }
}
