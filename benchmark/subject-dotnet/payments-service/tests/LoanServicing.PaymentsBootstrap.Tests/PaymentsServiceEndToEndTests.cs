using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.PaymentsBootstrap.Tests;

/// <summary>HTTP in, saga and outbox in the real database; the loan's replies are fed in by hand.</summary>
public sealed class PaymentsServiceEndToEndTests : IClassFixture<PaymentsServiceEndToEndTests.Service>
{
    private const string Loan = "0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";
    private static readonly Currency Eur = Currency.GetInstance("EUR");

    /// <summary>The running service, shared by the tests of the class.</summary>
    public sealed class Service : IDisposable
    {
        internal PaymentsServiceFactory Factory { get; } = new();

        internal HttpClient Client { get; }

        public Service()
        {
            Client = Factory.CreateClient();
        }

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
        }
    }

    private readonly Service _service;
    private readonly TestDb _db = new(TestPostgres.DataSource());

    public PaymentsServiceEndToEndTests(Service service)
    {
        _service = service;
    }

    private IHandleLoanReply LoanReplies => _service.Factory.Services.GetRequiredService<IHandleLoanReply>();

    private IProcessRefunds ProcessRefunds => _service.Factory.Services.GetRequiredService<IProcessRefunds>();

    private ISweepSagas SweepSagas => _service.Factory.Services.GetRequiredService<ISweepSagas>();

    private async Task<HttpResponseMessage> Post(string? key, string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/payments")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        return await _service.Client.SendAsync(request);
    }

    private static string Body(string loan, string amount) =>
        "{\"loanId\":\"" + loan + "\",\"amount\":{\"amount\":\"" + amount + "\",\"currency\":\"EUR\"}}";

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private async Task<JsonElement> Payment(string id) => await Json(await _service.Client.GetAsync("/v1/payments/" + id));

    /// <summary>Accepts a payment on a fresh loan; returns its id.</summary>
    private async Task<string> Accept(string amount)
    {
        HttpResponseMessage accepted = await Post(Guid.NewGuid().ToString(), Body(Guid.NewGuid().ToString(), amount));
        accepted.StatusCode.Should().Be(HttpStatusCode.Accepted);
        return (await Json(accepted)).GetProperty("id").GetString()!;
    }

    private Guid SagaOf(string paymentId) => _db.Uuid("SELECT id FROM payment_sagas WHERE payment_id = $1::uuid", paymentId);

    private IHandleLoanReply.Applied Applied(string paymentId, string applied, string excess)
    {
        Guid saga = SagaOf(paymentId);
        return new IHandleLoanReply.Applied(Guid.NewGuid(), saga, PaymentAllocationSaga.CommandId(new SagaId(saga), Step.APPLY_TO_LOAN),
            new Money(decimal.Parse(applied, System.Globalization.CultureInfo.InvariantCulture), Eur),
            new Money(decimal.Parse(excess, System.Globalization.CultureInfo.InvariantCulture), Eur));
    }

    [Fact]
    public async Task a_payment_is_accepted_stored_and_the_command_is_in_the_outbox()
    {
        string loan = Guid.NewGuid().ToString();
        HttpResponseMessage accepted = await Post("accept-" + Guid.NewGuid(), Body(loan, "400.00"));

        accepted.StatusCode.Should().Be(HttpStatusCode.Accepted);
        JsonElement created = await Json(accepted);
        string id = created.GetProperty("id").GetString()!;
        accepted.Headers.Location!.OriginalString.Should().Be("/v1/payments/" + id);
        created.GetProperty("status").GetString().Should().Be("AWAITING_LOAN");

        JsonElement read = await Payment(id);
        read.GetProperty("status").GetString().Should().Be("AWAITING_LOAN");
        read.GetProperty("loanId").GetString().Should().Be(loan);
        read.GetProperty("amount").GetProperty("amount").GetString().Should().Be("400.00");
        _db.Count("SELECT count(*) FROM payment_sagas WHERE payment_id = $1::uuid AND state = 'AWAITING_LOAN' "
            + "AND step = 'APPLY_TO_LOAN' AND attempts = 0 AND deadline IS NOT NULL AND version = 1", id).Should().Be(1);
        Guid saga = SagaOf(id);
        _db.Text("SELECT payload->>'commandId' FROM outbox WHERE aggregate_id = $1::uuid "
            + "AND event_type = 'payments.ApplyPaymentToLoan.v1'", loan)
            .Should().Be(PaymentAllocationSaga.CommandId(new SagaId(saga), Step.APPLY_TO_LOAN).ToString());
    }

    [Fact]
    public async Task a_replayed_post_is_one_payment()
    {
        string key = "replay-" + Guid.NewGuid();
        string loan = Guid.NewGuid().ToString();

        HttpResponseMessage first = await Post(key, Body(loan, "10.00"));
        HttpResponseMessage second = await Post(key, Body(loan, "10.00"));

        second.StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await Json(second)).GetProperty("id").GetString().Should().Be((await Json(first)).GetProperty("id").GetString());
        _db.Count("SELECT count(*) FROM payments WHERE loan_id = $1::uuid", loan).Should().Be(1);
        (await Post(key, Body(loan, "11.00"))).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task a_payment_applied_in_full_completes()
    {
        string id = await Accept("100.00");

        LoanReplies.Handle(Applied(id, "100.00", "0.00"));

        JsonElement read = await Payment(id);
        read.GetProperty("status").GetString().Should().Be("COMPLETED");
        read.GetProperty("applied").GetProperty("amount").GetString().Should().Be("100.00");
        _db.Count("SELECT count(*) FROM outbox WHERE event_type = 'payments.PaymentCompleted.v1' "
            + "AND payload->>'paymentId' = $1", id).Should().Be(1);
    }

    [Fact]
    public async Task an_overpayment_is_refunded_by_the_refund_worker_then_completes()
    {
        string id = await Accept("100.00");

        LoanReplies.Handle(Applied(id, "80.00", "20.00"));
        (await Payment(id)).GetProperty("status").GetString().Should().Be("REFUND_PENDING");
        _db.Count("SELECT count(*) FROM outbox WHERE event_type = 'payments.RefundRequested.v1' "
            + "AND payload->>'paymentId' = $1", id).Should().Be(1);
        ProcessRefunds.Process();

        JsonElement read = await Payment(id);
        read.GetProperty("status").GetString().Should().Be("COMPLETED");
        read.GetProperty("refunded").GetProperty("amount").GetString().Should().Be("20.00");
        _db.Count("SELECT count(*) FROM refunds WHERE payment_id = $1::uuid AND status = 'SUCCEEDED'", id).Should().Be(1);
    }

    [Fact]
    public async Task a_rejection_is_compensated_with_a_full_refund()
    {
        string id = await Accept("100.00");
        Guid saga = SagaOf(id);

        LoanReplies.Handle(new IHandleLoanReply.Rejected(Guid.NewGuid(), saga,
            PaymentAllocationSaga.CommandId(new SagaId(saga), Step.APPLY_TO_LOAN), RejectionReason.LOAN_CLOSED));
        ProcessRefunds.Process();

        JsonElement read = await Payment(id);
        read.GetProperty("status").GetString().Should().Be("REFUNDED");
        read.GetProperty("rejectionReason").GetString().Should().Be("LOAN_CLOSED");
        read.GetProperty("refunded").GetProperty("amount").GetString().Should().Be("100.00");
        _db.Count("SELECT count(*) FROM outbox WHERE event_type = 'payments.PaymentRefunded.v1' "
            + "AND payload->>'paymentId' = $1", id).Should().Be(1);
    }

    [Fact]
    public async Task a_duplicate_reply_changes_nothing()
    {
        string id = await Accept("100.00");
        IHandleLoanReply.Applied reply = Applied(id, "100.00", "0.00");

        LoanReplies.Handle(reply);
        LoanReplies.Handle(reply);
        LoanReplies.Handle(Applied(id, "100.00", "0.00"));

        (await Payment(id)).GetProperty("status").GetString().Should().Be("COMPLETED");
        _db.Count("SELECT count(*) FROM outbox WHERE event_type = 'payments.PaymentCompleted.v1' "
            + "AND payload->>'paymentId' = $1", id).Should().Be(1);
        _db.Count("SELECT count(*) FROM inbox WHERE message_id = $1::uuid", reply.MessageId.ToString()).Should().Be(1);
    }

    [Fact]
    public async Task the_sweeper_resends_an_unanswered_command_with_the_same_command_id()
    {
        string id = await Accept("100.00");
        _db.Execute("UPDATE payment_sagas SET deadline = now() - interval '1 minute' WHERE payment_id = $1::uuid", id);

        SweepSagas.Sweep().Should().BeGreaterThanOrEqualTo(1);

        _db.Count("SELECT count(*) FROM payment_sagas WHERE payment_id = $1::uuid AND attempts = 1 "
            + "AND state = 'AWAITING_LOAN'", id).Should().Be(1);
        _db.Count("SELECT count(*) FROM outbox WHERE event_type = 'payments.ApplyPaymentToLoan.v1' "
            + "AND payload->>'paymentId' = $1", id).Should().Be(2);
        _db.Count("SELECT count(DISTINCT payload->>'commandId') FROM outbox WHERE "
            + "event_type = 'payments.ApplyPaymentToLoan.v1' AND payload->>'paymentId' = $1", id).Should().Be(1);
        _db.Count("SELECT count(DISTINCT id) FROM outbox WHERE "
            + "event_type = 'payments.ApplyPaymentToLoan.v1' AND payload->>'paymentId' = $1", id).Should().Be(2);
    }

    [Fact]
    public async Task the_sweeper_fails_a_saga_after_three_resends()
    {
        string id = await Accept("100.00");
        for (int i = 0; i < 4; i++)
        {
            _db.Execute("UPDATE payment_sagas SET deadline = now() - interval '1 minute' WHERE payment_id = $1::uuid "
                + "AND state = 'AWAITING_LOAN'", id);
            SweepSagas.Sweep();
        }

        (await Payment(id)).GetProperty("status").GetString().Should().Be("FAILED");
        _db.Count("SELECT count(*) FROM payment_sagas WHERE payment_id = $1::uuid AND state = 'FAILED' "
            + "AND step = 'APPLY_TO_LOAN' AND deadline IS NULL", id).Should().Be(1);
        _db.Count("SELECT count(*) FROM outbox WHERE event_type = 'payments.ApplyPaymentToLoan.v1' "
            + "AND payload->>'paymentId' = $1", id).Should().Be(4);
        LoanReplies.Handle(Applied(id, "100.00", "0.00"));
        (await Payment(id)).GetProperty("status").GetString().Should().Be("FAILED");
    }

    [Fact]
    public async Task bad_requests_are_problem_details()
    {
        (await Post(null, Body(Loan, "1.00"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        HttpResponseMessage negative = await Post("neg-" + Guid.NewGuid(), Body(Loan, "-1.00"));
        negative.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Json(negative)).GetProperty("code").GetString().Should().Be("invalid-payment");
        HttpResponseMessage zero = await Post("zero-" + Guid.NewGuid(), Body(Loan, "0.00"));
        zero.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        HttpResponseMessage missing = await _service.Client.GetAsync("/v1/payments/" + Guid.NewGuid());
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Json(missing)).GetProperty("type").GetString().Should().Be("/problems/payment-not-found");
    }

    [Fact]
    public async Task health_endpoints_follow_the_runtime_contract()
    {
        foreach (string path in new[] { "/health/live", "/health/ready" })
        {
            HttpResponseMessage response = await _service.Client.GetAsync(path);

            response.StatusCode.Should().Be(HttpStatusCode.OK, path);
            (await response.Content.ReadAsStringAsync()).Should().Contain("UP");
        }
    }
}
