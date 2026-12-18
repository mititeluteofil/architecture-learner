using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Confluent.Kafka;
using FluentAssertions;
using Json.Schema;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>
/// The loan command listener on a real broker (ADR-0024): reply per command, one effect per <c>commandId</c>
/// (even when a resend arrives under a new envelope id), rejections that are still answered, and poison messages
/// on the dead-letter topic. The factory is disposed afterwards so its consumer does not steal later tests' commands
/// (the counterpart of <c>@DirtiesContext(AFTER_CLASS)</c>).
/// </summary>
public sealed class LoanCommandsListenerKafkaTests : IClassFixture<LoanCommandsListenerKafkaTests.Service>
{
    private const string Commands = "loan.commands.v1";
    private const string Replies = "loan.replies.v1";
    private static readonly string Schemas = Path.Combine(AppContext.BaseDirectory, "contracts", "events", "loan");
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(60);

    /// <summary>The running service, shared by the tests of the class.</summary>
    public sealed class Service : IDisposable
    {
        internal LoanServiceFactory Factory { get; } = new(new Dictionary<string, string>
        {
            ["loan.messaging.enabled"] = "true",
            ["loan.outbox.relay.interval"] = "PT0.1S",
            ["loan.messaging.retry.initial-interval"] = "PT0.05S",
            ["loan.messaging.retry.max-interval"] = "PT0.2S",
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

    public LoanCommandsListenerKafkaTests(Service service)
    {
        _client = service.Client;
    }

    private async Task<HttpResponseMessage> Post(string path, string? body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString());
        return await _client.SendAsync(request);
    }

    private async Task<string> Loan(bool activate)
    {
        string originate = $$"""
            {"borrowerId":"{{Guid.NewGuid()}}","principal":{"amount":"1000.00","currency":"EUR"},
             "annualInterestRatePercent":"12","termMonths":3,"firstDueDate":"{{DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(1):yyyy-MM-dd}}"}
            """;
        HttpResponseMessage created = await Post("/v1/loans", originate);
        if (activate)
        {
            await Post(created.Headers.Location!.OriginalString + "/activation", null);
        }

        return JsonNode.Parse(await created.Content.ReadAsStringAsync())!["id"]!.GetValue<string>();
    }

    private static string Send(string loanId, Guid commandId, string amount, string currency)
    {
        string message = CommandMessages.ApplyPayment(Guid.NewGuid(), commandId, Guid.NewGuid(), Guid.NewGuid(), loanId, amount, currency);
        KafkaSupport.Send(Commands, loanId, message);
        return message;
    }

    private static List<JsonNode> RepliesTo(Guid commandId, int expected)
    {
        List<ConsumeResult<string, string>> records = KafkaSupport.Consume(Replies,
            all => all.Count(r => IsReplyTo(r, commandId)) >= expected, Wait);
        return records.Where(r => IsReplyTo(r, commandId)).Select(KafkaSupport.Envelope).ToList();
    }

    private static bool IsReplyTo(ConsumeResult<string, string> record, Guid commandId) =>
        KafkaSupport.Envelope(record)["data"]!["commandId"]!.GetValue<string>() == commandId.ToString();

    private static void AssertValid(JsonNode reply)
    {
        string file = reply["type"]!.GetValue<string>()["loan.".Length..] + ".json";
        JsonSchema schema = JsonSchema.FromText(File.ReadAllText(Path.Combine(Schemas, file)));
        schema.Evaluate(reply["data"], new EvaluationOptions { OutputFormat = OutputFormat.List, RequireFormatValidation = true })
            .IsValid.Should().BeTrue(reply.ToJsonString());
    }

    private static long InboxRows(Guid commandId) =>
        new TestDb(TestPostgres.DataSource()).Count("SELECT count(*) FROM inbox WHERE message_id = $1", commandId);

    private async Task<decimal> Outstanding(string loanId)
    {
        JsonNode loan = JsonNode.Parse(await _client.GetStringAsync("/v1/loans/" + loanId))!;
        return decimal.Parse(loan["outstanding"]!["amount"]!.GetValue<string>(), CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task a_command_is_applied_and_answered_on_the_replies_topic()
    {
        string loanId = await Loan(true);
        var commandId = Guid.NewGuid();
        Send(loanId, commandId, "400.00", "EUR");

        JsonNode reply = RepliesTo(commandId, 1)[0];

        reply["type"]!.GetValue<string>().Should().Be("loan.PaymentAppliedToLoan.v1");
        reply["subject"]!.GetValue<string>().Should().Be(loanId);
        reply["data"]!["applied"]!["amount"]!.GetValue<string>().Should().Be("400.00");
        reply["data"]!["excess"]!["amount"]!.GetValue<string>().Should().Be("0.00");
        reply["data"]!["loanId"]!.GetValue<string>().Should().Be(loanId);
        AssertValid(reply);
        InboxRows(commandId).Should().Be(1);
        (await Outstanding(loanId)).Should().Be(616.70m);
    }

    [Fact]
    public async Task an_overpayment_replies_with_the_excess()
    {
        string loanId = await Loan(true);
        var commandId = Guid.NewGuid();
        Send(loanId, commandId, "5000.00", "EUR");

        JsonNode reply = RepliesTo(commandId, 1)[0];

        reply["type"]!.GetValue<string>().Should().Be("loan.PaymentAppliedToLoan.v1");
        reply["data"]!["excess"]!["amount"]!.GetValue<string>().Should().NotBe("0.00");
        AssertValid(reply);
    }

    [Fact]
    public async Task a_resend_under_a_new_envelope_id_is_applied_once_and_answered_once()
    {
        string loanId = await Loan(true);
        var commandId = Guid.NewGuid();
        var sagaId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        for (int i = 0; i < 3; i++)
        {
            KafkaSupport.Send(Commands, loanId, CommandMessages.ApplyPayment(Guid.NewGuid(), commandId, sagaId, paymentId, loanId, "100.00", "EUR"));
        }

        // Same key, same partition: once the marker is answered, the three copies have all been handled.
        var marker = Guid.NewGuid();
        Send(loanId, marker, "1.00", "EUR");
        RepliesTo(marker, 1);

        RepliesTo(commandId, 1).Should().HaveCount(1);
        InboxRows(commandId).Should().Be(1);
        // 101.00 in total: 100.00 once and the marker's 1.00 (a second 100.00 would leave less outstanding).
        decimal outstanding = await Outstanding(loanId);
        outstanding.Should().BeGreaterThan(700.00m);
        (1000.00m - outstanding).Should().BeLessThan(101.00m);
    }

    [Fact]
    public async Task a_refused_payment_is_still_answered_with_a_rejection()
    {
        string draft = await Loan(false);
        var closed = Guid.NewGuid();
        Send(draft, closed, "100.00", "EUR");
        JsonNode closedReply = RepliesTo(closed, 1)[0];
        closedReply["type"]!.GetValue<string>().Should().Be("loan.PaymentRejectedByLoan.v1");
        closedReply["data"]!["reason"]!.GetValue<string>().Should().Be("LOAN_CLOSED");
        AssertValid(closedReply);
        // The refusal did not roll the inbox row back: the reply and its row commit together.
        InboxRows(closed).Should().Be(1);

        var missing = Guid.NewGuid();
        Send("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b", missing, "100.00", "EUR");
        RepliesTo(missing, 1)[0]["data"]!["reason"]!.GetValue<string>().Should().Be("NOT_FOUND");

        var usd = Guid.NewGuid();
        Send(await Loan(true), usd, "100.00", "USD");
        JsonNode mismatch = RepliesTo(usd, 1)[0];
        mismatch["data"]!["reason"]!.GetValue<string>().Should().Be("CURRENCY_MISMATCH");
        AssertValid(mismatch);
    }

    [Fact]
    public void a_message_that_cannot_be_parsed_goes_straight_to_the_dead_letter_topic()
    {
        const string poison = "{\"this\":\"is not a command\"}";
        KafkaSupport.Send(Commands, "poison-" + Guid.NewGuid(), poison);

        List<ConsumeResult<string, string>> dead = KafkaSupport.Consume(Commands + ".dlt",
            records => records.Any(r => r.Message.Value == poison), Wait);

        dead.Should().Contain(r => r.Message.Value == poison);
    }

    [Fact]
    public void a_command_with_an_unreadable_amount_is_dead_lettered()
    {
        const string loanId = "0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";
        string bad = CommandMessages.ApplyPayment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), loanId, "ten", "EUR");
        KafkaSupport.Send(Commands, loanId, bad);

        List<ConsumeResult<string, string>> dead = KafkaSupport.Consume(Commands + ".dlt",
            records => records.Any(r => r.Message.Value == bad), Wait);

        dead.Should().Contain(r => r.Message.Value == bad);
    }
}
