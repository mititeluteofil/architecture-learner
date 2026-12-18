using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Confluent.Kafka;
using FluentAssertions;
using Json.Schema;

namespace LoanServicing.PaymentsBootstrap.Tests;

/// <summary>
/// Payments on a real broker (ADR-0024): the saga's command and events leave through the outbox relay, the loan's
/// replies and events arrive through the listeners, with an inbox, retries and a dead-letter topic. The loan's side is
/// played by the test. The service is disposed afterwards so its consumers do not steal later tests' messages (the
/// counterpart of <c>@DirtiesContext(AFTER_CLASS)</c>).
/// </summary>
public sealed class PaymentsKafkaTests : IClassFixture<PaymentsKafkaTests.Service>
{
    private static readonly string Schemas = Path.Combine(AppContext.BaseDirectory, "contracts", "events", "payments");
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(60);

    /// <summary>The running service, shared by the tests of the class.</summary>
    public sealed class Service : IDisposable
    {
        internal PaymentsServiceFactory Factory { get; } = new(new Dictionary<string, string>
        {
            ["payments.messaging.enabled"] = "true",
            ["payments.sagas.scheduling.enabled"] = "true",
            ["payments.sagas.refund-interval"] = "PT0.2S",
            ["payments.outbox.relay.interval"] = "PT0.1S",
            ["payments.messaging.retry.initial-interval"] = "PT0.05S",
            ["payments.messaging.retry.max-interval"] = "PT0.2S",
            ["KAFKA_BOOTSTRAP_SERVERS"] = KafkaSupport.BootstrapServers,
        });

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

    private readonly HttpClient _client;

    public PaymentsKafkaTests(Service service)
    {
        _client = service.Client;
    }

    private async Task<JsonNode> Accept(string loanId, string amount)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/payments")
        {
            Content = new StringContent(
                "{\"loanId\":\"" + loanId + "\",\"amount\":{\"amount\":\"" + amount + "\",\"currency\":\"EUR\"}}",
                Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString());
        HttpResponseMessage response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
    }

    private async Task<JsonNode> Status(string paymentId) =>
        JsonNode.Parse(await _client.GetStringAsync("/v1/payments/" + paymentId))!;

    private async Task AwaitStatus(string paymentId, string expected)
    {
        DateTime deadline = DateTime.UtcNow + Wait;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                if ((await Status(paymentId))["status"]!.GetValue<string>() == expected)
                {
                    break;
                }
            }
            catch (Exception e) when (e is HttpRequestException or InvalidOperationException)
            {
                // Not there yet.
            }

            await Task.Delay(100);
        }

        (await Status(paymentId))["status"]!.GetValue<string>().Should().Be(expected);
    }

    private static async Task Await(Func<bool> condition)
    {
        DateTime deadline = DateTime.UtcNow + Wait;
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100);
        }
    }

    private static bool About(ConsumeResult<string, string> record, string type, string paymentId)
    {
        try
        {
            JsonNode envelope = KafkaSupport.Envelope(record);
            return envelope["type"]!.GetValue<string>() == type
                && envelope["data"]?["paymentId"]?.GetValue<string>() == paymentId;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or NullReferenceException)
        {
            return false;
        }
    }

    private static JsonNode EventOf(string topic, string type, string paymentId)
    {
        List<ConsumeResult<string, string>> records = KafkaSupport.Consume(topic,
            found => found.Any(r => About(r, type, paymentId)), Wait);
        ConsumeResult<string, string>? match = records.FirstOrDefault(r => About(r, type, paymentId));
        return match is null
            ? throw new Xunit.Sdk.XunitException("no " + type + " for " + paymentId)
            : KafkaSupport.Envelope(match);
    }

    private static void AssertValid(JsonNode envelope)
    {
        string type = envelope["type"]!.GetValue<string>();
        string file = type[(type.IndexOf('.', StringComparison.Ordinal) + 1)..] + ".json";
        JsonSchema schema = JsonSchema.FromText(File.ReadAllText(Path.Combine(Schemas, file)));
        schema.Evaluate(envelope["data"], new EvaluationOptions { OutputFormat = OutputFormat.List, RequireFormatValidation = true })
            .IsValid.Should().BeTrue(envelope.ToJsonString());
    }

    private static string Envelope(Guid id, string type, string loanId, string data) =>
        "{\"id\":\"" + id + "\",\"type\":\"" + type + "\",\"source\":\"/loan-service\",\"subject\":\"" + loanId
        + "\",\"time\":\"" + DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", System.Globalization.CultureInfo.InvariantCulture)
        + "\",\"data\":" + data + "}";

    private static string Ids(JsonNode command) =>
        "\"sagaId\":\"" + command["data"]!["sagaId"]!.GetValue<string>() + "\",\"commandId\":\""
        + command["data"]!["commandId"]!.GetValue<string>() + "\",\"paymentId\":\""
        + command["data"]!["paymentId"]!.GetValue<string>() + "\",\"loanId\":\""
        + command["data"]!["loanId"]!.GetValue<string>() + "\"";

    private static string Applied(JsonNode command, string applied, string excess) =>
        "{" + Ids(command) + ",\"applied\":{\"amount\":\"" + applied + "\",\"currency\":\"EUR\"},"
        + "\"excess\":{\"amount\":\"" + excess + "\",\"currency\":\"EUR\"}}";

    private static JsonNode CommandFor(string paymentId) =>
        EventOf("loan.commands.v1", "payments.ApplyPaymentToLoan.v1", paymentId);

    // ---- outgoing ----

    [Fact]
    public async Task the_saga_command_reaches_the_loan_commands_topic_keyed_by_the_loan()
    {
        string loan = Guid.NewGuid().ToString();
        string paymentId = (await Accept(loan, "250.00"))["id"]!.GetValue<string>();

        JsonNode command = CommandFor(paymentId);

        AssertValid(command);
        command["source"]!.GetValue<string>().Should().Be("/payments-service");
        command["subject"]!.GetValue<string>().Should().Be(loan);
        command["data"]!["amount"]!["amount"]!.GetValue<string>().Should().Be("250.00");
        command["data"]!["loanId"]!.GetValue<string>().Should().Be(loan);
        List<ConsumeResult<string, string>> records = KafkaSupport.Consume("loan.commands.v1",
            found => found.Any(r => About(r, "payments.ApplyPaymentToLoan.v1", paymentId)), Wait);
        records.Where(r => About(r, "payments.ApplyPaymentToLoan.v1", paymentId))
            .Should().NotBeEmpty().And.OnlyContain(r => r.Message.Key == loan);
    }

    // ---- the three paths, with the loan played by the test ----

    [Fact]
    public async Task a_reply_applied_in_full_completes_the_payment_and_publishes_payment_completed()
    {
        string loan = Guid.NewGuid().ToString();
        string paymentId = (await Accept(loan, "100.00"))["id"]!.GetValue<string>();
        JsonNode command = CommandFor(paymentId);

        KafkaSupport.Send("loan.replies.v1", loan, Envelope(Guid.NewGuid(), "loan.PaymentAppliedToLoan.v1", loan,
            Applied(command, "100.00", "0.00")));

        await AwaitStatus(paymentId, "COMPLETED");
        JsonNode completed = EventOf("payment.events.v1", "payments.PaymentCompleted.v1", paymentId);
        AssertValid(completed);
        completed["data"]!["applied"]!["amount"]!.GetValue<string>().Should().Be("100.00");
        completed["data"]!["refunded"]!["amount"]!.GetValue<string>().Should().Be("0.00");
    }

    [Fact]
    public async Task an_overpayment_is_refunded_and_completes()
    {
        string loan = Guid.NewGuid().ToString();
        string paymentId = (await Accept(loan, "100.00"))["id"]!.GetValue<string>();
        JsonNode command = CommandFor(paymentId);

        KafkaSupport.Send("loan.replies.v1", loan, Envelope(Guid.NewGuid(), "loan.PaymentAppliedToLoan.v1", loan,
            Applied(command, "80.00", "20.00")));

        await AwaitStatus(paymentId, "COMPLETED");
        JsonNode requested = EventOf("payment.events.v1", "payments.RefundRequested.v1", paymentId);
        AssertValid(requested);
        requested["data"]!["amount"]!["amount"]!.GetValue<string>().Should().Be("20.00");
        requested["data"]!["reason"]!.GetValue<string>().Should().Be("EXCESS");
        JsonNode completed = EventOf("payment.events.v1", "payments.PaymentCompleted.v1", paymentId);
        AssertValid(completed);
        completed["data"]!["refunded"]!["amount"]!.GetValue<string>().Should().Be("20.00");
    }

    [Fact]
    public async Task a_rejection_is_compensated_and_publishes_payment_refunded()
    {
        string loan = Guid.NewGuid().ToString();
        string paymentId = (await Accept(loan, "100.00"))["id"]!.GetValue<string>();
        JsonNode command = CommandFor(paymentId);

        KafkaSupport.Send("loan.replies.v1", loan, Envelope(Guid.NewGuid(), "loan.PaymentRejectedByLoan.v1", loan,
            "{" + Ids(command) + ",\"reason\":\"LOAN_CLOSED\"}"));

        await AwaitStatus(paymentId, "REFUNDED");
        JsonNode refunded = EventOf("payment.events.v1", "payments.PaymentRefunded.v1", paymentId);
        AssertValid(refunded);
        refunded["data"]!["reason"]!.GetValue<string>().Should().Be("LOAN_CLOSED");
        refunded["data"]!["amount"]!["amount"]!.GetValue<string>().Should().Be("100.00");
    }

    // ---- inbox, DLT, loan_view ----

    [Fact]
    public async Task a_reply_delivered_twice_has_one_effect()
    {
        string loan = Guid.NewGuid().ToString();
        string paymentId = (await Accept(loan, "100.00"))["id"]!.GetValue<string>();
        JsonNode command = CommandFor(paymentId);
        var envelopeId = Guid.NewGuid();
        string reply = Envelope(envelopeId, "loan.PaymentAppliedToLoan.v1", loan, Applied(command, "100.00", "0.00"));

        KafkaSupport.Send("loan.replies.v1", loan, reply);
        KafkaSupport.Send("loan.replies.v1", loan, reply);
        // same key, same partition: once the marker has been handled, both copies have been too
        string markerPayment = (await Accept(loan, "5.00"))["id"]!.GetValue<string>();
        KafkaSupport.Send("loan.replies.v1", loan, Envelope(Guid.NewGuid(), "loan.PaymentAppliedToLoan.v1", loan,
            Applied(CommandFor(markerPayment), "5.00", "0.00")));
        await AwaitStatus(markerPayment, "COMPLETED");

        await AwaitStatus(paymentId, "COMPLETED");
        var db = new TestDb(TestPostgres.DataSource());
        db.Count("SELECT count(*) FROM inbox WHERE message_id = $1", envelopeId).Should().Be(1);
        db.Count("SELECT count(*) FROM outbox WHERE event_type = 'payments.PaymentCompleted.v1' "
            + "AND payload->>'paymentId' = $1", paymentId).Should().Be(1);
    }

    [Fact]
    public void a_message_that_cannot_be_parsed_goes_to_the_dead_letter_topic()
    {
        const string poison = "{\"this\":\"is not a reply\"}";
        KafkaSupport.Send("loan.replies.v1", "poison-" + Guid.NewGuid(), poison);

        List<ConsumeResult<string, string>> dead = KafkaSupport.Consume("loan.replies.v1.dlt",
            records => records.Any(r => r.Message.Value == poison), Wait);

        dead.Should().Contain(r => r.Message.Value == poison);
    }

    [Fact]
    public async Task loan_events_fill_the_loan_view_cache()
    {
        string loan = Guid.NewGuid().ToString();
        KafkaSupport.Send("loan.events.v1", loan, Envelope(Guid.NewGuid(), "loan.LoanOriginated.v1", loan,
            "{\"loanId\":\"" + loan + "\",\"principal\":{\"amount\":\"1000.00\",\"currency\":\"EUR\"}}"));
        KafkaSupport.Send("loan.events.v1", loan, Envelope(Guid.NewGuid(), "loan.LoanActivated.v1", loan,
            "{\"loanId\":\"" + loan + "\",\"on\":\"2030-01-10\"}"));

        var db = new TestDb(TestPostgres.DataSource());
        await Await(() => db.Count("SELECT count(*) FROM loan_view WHERE loan_id = $1::uuid AND state = 'ACTIVE'", loan) == 1);

        db.Text("SELECT currency || '/' || state FROM loan_view WHERE loan_id = $1::uuid", loan).Should().Be("EUR/ACTIVE");
    }
}
