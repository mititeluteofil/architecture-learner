using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Confluent.Kafka;
using FluentAssertions;
using LoanServicing.LoanService.Bootstrap;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LoanServicing.PaymentsService.Bootstrap.Tests;

/// <summary>
/// P6 end to end: loan-service and payments-service run in one process, as two applications with their own database
/// user, migration folder and Kafka consumer group, against one Postgres and one Kafka. Everything between them goes
/// through the real outbox, topics, inbox and saga; the relays, the sweeper and the refund worker are fast.
/// <list type="bullet">
/// <item>happy path: the whole payment is applied, the saga completes</item>
/// <item>overpayment: the excess is refunded, the loan is paid in full</item>
/// <item>rejection: the whole amount is refunded, with PaymentRefunded</item>
/// <item>loan-service stopped mid-saga: the sweeper resends, and the payment is applied exactly once</item>
/// </list>
/// </summary>
[TestCaseOrderer(OrderedByAttributeOrderer.TypeName, OrderedByAttributeOrderer.AssemblyName)]
public sealed class PaymentAllocationSystemTest(PaymentAllocationSystemTest.Services services)
    : IClassFixture<PaymentAllocationSystemTest.Services>
{
    private const string Borrower = "0190a1b2-0000-7000-8000-000000000001";

    private static Guid _paidInFullLoan;

    /// <summary>Both applications; started once for the four scenarios.</summary>
    public sealed class Services : IAsyncLifetime
    {
        internal WebApplication Loan { get; private set; } = null!;

        internal WebApplication Payments { get; private set; } = null!;

        internal HttpClient LoanApi { get; private set; } = null!;

        internal HttpClient PaymentsApi { get; private set; } = null!;

        public async Task InitializeAsync()
        {
            await StartLoan();
            Payments = PaymentsServiceApplication.Build(
            [
                "--PORT=0",
                "--Payments:Outbox:Relay:InitialDelay=00:00:00", "--Payments:Outbox:Relay:Interval=00:00:00.2",
                "--Payments:Saga:SweepInitialDelay=00:00:01", "--Payments:Saga:SweepInterval=00:00:01",
                "--Payments:Refunds:InitialDelay=00:00:00", "--Payments:Refunds:Interval=00:00:00.5",
                // Short enough to see resends, long enough that a healthy loan-service answers first.
                "--Payments:Saga:Timeout=00:00:04", "--Payments:Saga:MaxResends=6",
            ]);
            await Payments.StartAsync();
            PaymentsApi = ClientOf(Payments);
        }

        internal async Task StartLoan()
        {
            Loan = LoanServiceApplication.Build(
            [
                "--PORT=0",
                "--DATABASE_URL=" + TestInfrastructure.LoanDatabaseUrl(),
                "--KAFKA_BOOTSTRAP_SERVERS=" + TestInfrastructure.KafkaBootstrapServers(),
                "--Loan:Migrations:Enabled=true",
                "--Loan:Migrations:Location=" + TestInfrastructure.Migrations("loan"),
                "--Loan:Outbox:Relay:InitialDelay=00:00:00", "--Loan:Outbox:Relay:Interval=00:00:00.2",
                "--Loan:Outbox:Janitor:InitialDelay=01:00:00",
            ]);
            await Loan.StartAsync();
            LoanApi = ClientOf(Loan);
        }

        internal async Task StopLoan()
        {
            await Loan.StopAsync();
            await Loan.DisposeAsync();
        }

        public async Task DisposeAsync()
        {
            await Payments.StopAsync();
            await Payments.DisposeAsync();
            await Loan.StopAsync();
            await Loan.DisposeAsync();
        }

        private static HttpClient ClientOf(WebApplication app)
        {
            // Bound to port 0 on all interfaces: the server reports the real port.
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            var port = new Uri(address.Replace("[::]", "localhost").Replace("+", "localhost").Replace("0.0.0.0", "localhost")).Port;
            return new HttpClient { BaseAddress = new Uri($"http://localhost:{port}") };
        }
    }

    // ---- helpers ------------------------------------------------------------------------------------------------

    private static string Today => DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<JsonNode> Json(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

    private static StringContent Body(string json) => new(json, Encoding.UTF8, "application/json");

    private async Task<HttpResponseMessage> PostLoan()
    {
        var firstDueDate = DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/loans")
        {
            Content = Body($$"""
                {"borrowerId":"{{Borrower}}","principal":{"amount":"1200.00","currency":"EUR"},
                 "annualRatePercent":6,"termMonths":12,"firstDueDate":"{{firstDueDate}}"}
                """),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await services.LoanApi.SendAsync(request);
    }

    /// <summary>Originates and activates a 1200.00 EUR loan, 6 % over 12 months; returns its id.</summary>
    private async Task<Guid> ActiveLoan()
    {
        var created = await PostLoan();
        created.StatusCode.Should().Be(System.Net.HttpStatusCode.Created);
        var id = Guid.Parse((await Json(created))["id"]!.GetValue<string>());
        var activated = await services.LoanApi.PostAsync($"/v1/loans/{id}/activation", null);
        ((int)activated.StatusCode).Should().Be(200);
        return id;
    }

    private async Task<JsonNode> LoanOf(Guid id) => await Json(await services.LoanApi.GetAsync($"/v1/loans/{id}"));

    private async Task<Guid> Pay(Guid loanId, string amount)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/payments")
        {
            Content = Body($$"""{"loanId":"{{loanId}}","amount":{"amount":"{{amount}}","currency":"EUR"},"receivedOn":"{{Today}}"}"""),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await services.PaymentsApi.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        ((int)response.StatusCode).Should().Be(202, text);
        response.Headers.Location.Should().NotBeNull();
        return Guid.Parse(JsonNode.Parse(text)!["paymentId"]!.GetValue<string>());
    }

    private async Task<JsonNode> Payment(Guid id) => await Json(await services.PaymentsApi.GetAsync($"/v1/payments/{id}"));

    private async Task<JsonNode> AwaitStatus(Guid paymentId, string status)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        string? last = null;
        while (DateTime.UtcNow < deadline)
        {
            last = (await Payment(paymentId))["status"]?.GetValue<string>();
            if (last == status)
            {
                return await Payment(paymentId);
            }

            await Task.Delay(200);
        }

        throw new Xunit.Sdk.XunitException($"Payment {paymentId} did not reach {status}; last status {last}");
    }

    private static T Query<T>(string sql, object parameter, Func<NpgsqlDataReader, T> read)
    {
        using var connection = TestInfrastructure.OwnerConnection();
        using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("p", parameter);
        using var reader = command.ExecuteReader();
        reader.Read();
        return read(reader);
    }

    private static long Count(string sql, object parameter) => Query(sql, parameter, rs => rs.GetInt64(0));

    private static string Text(string sql, object parameter) => Query(sql, parameter, rs => rs.GetString(0));

    /// <summary>What <c>payment.events.v1</c> carries for one payment, by event type.</summary>
    private static Dictionary<string, JsonNode> PaymentEvents(Guid paymentId, int expected)
    {
        var events = new Dictionary<string, JsonNode>();
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = TestInfrastructure.KafkaBootstrapServers(),
            GroupId = "test-" + Guid.NewGuid(),
            AutoOffsetReset = AutoOffsetReset.Earliest,
        }).Build();
        consumer.Subscribe("payment.events.v1");
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline && events.Count < expected)
        {
            var record = consumer.Consume(TimeSpan.FromMilliseconds(500));
            if (record is null)
            {
                continue;
            }

            var envelope = JsonNode.Parse(record.Message.Value)!;
            if (envelope["data"]?["paymentId"]?.GetValue<string>() == paymentId.ToString())
            {
                events[envelope["type"]!.GetValue<string>()] = envelope;
            }
        }

        return events;
    }

    // ---- scenarios ----------------------------------------------------------------------------------------------

    [Fact]
    [Order(1)]
    public async Task a_payment_that_the_loan_takes_in_full_completes()
    {
        var loanId = await ActiveLoan();

        var paymentId = await Pay(loanId, "100.00");
        var completed = await AwaitStatus(paymentId, "COMPLETED");

        completed["applied"]!["amount"]!.GetValue<string>().Should().Be("100.00");
        completed["refunded"]!["amount"]!.GetValue<string>().Should().Be("0.00");
        // 6 % on 1200.00 over 12 months: first interest is 6.00, so 94.00 of the 100.00 repays principal.
        (await LoanOf(loanId))["outstanding"]!["amount"]!.GetValue<string>().Should().Be("1106.00");
        Count("SELECT count(*) FROM payments.refunds WHERE payment_id = @p", paymentId).Should().Be(0);

        var events = PaymentEvents(paymentId, 1);
        events.Keys.Should().BeEquivalentTo(["payment.PaymentCompleted.v1"]);
        var envelope = events["payment.PaymentCompleted.v1"];
        envelope["source"]!.GetValue<string>().Should().Be("/payments-service");
        envelope["dataschema"]!.GetValue<string>().Should().EndWith("/contracts/events/payment/PaymentCompleted.v1.json");
        envelope["data"]!["applied"]!["amount"]!.GetValue<string>().Should().Be("100.00");
    }

    [Fact]
    [Order(2)]
    public async Task an_overpayment_is_refunded_and_the_loan_is_paid_in_full()
    {
        var loanId = await ActiveLoan();

        var paymentId = await Pay(loanId, "5000.00");
        var completed = await AwaitStatus(paymentId, "COMPLETED");

        // The loan took what it was owed (principal plus the first month's interest) and returned the rest.
        completed["applied"]!["amount"]!.GetValue<string>().Should().Be("1239.32");
        completed["refunded"]!["amount"]!.GetValue<string>().Should().Be("3760.68");
        var loan = await LoanOf(loanId);
        loan["state"]!.GetValue<string>().Should().Be("PAID_IN_FULL");
        loan["outstanding"]!["amount"]!.GetValue<string>().Should().Be("0.00");
        Text("SELECT status FROM payments.refunds WHERE payment_id = @p", paymentId).Should().Be("ISSUED");
        Text("SELECT CAST(amount AS text) FROM payments.refunds WHERE payment_id = @p", paymentId).Should().Be("3760.6800");

        var events = PaymentEvents(paymentId, 2);
        events.Keys.Should().BeEquivalentTo(["payment.RefundIssued.v1", "payment.PaymentCompleted.v1"]);
        events["payment.RefundIssued.v1"]["data"]!["amount"]!["amount"]!.GetValue<string>().Should().Be("3760.68");
        _paidInFullLoan = loanId;
    }

    [Fact]
    [Order(3)]
    public async Task a_payment_the_loan_rejects_is_refunded_in_full()
    {
        // The loan of the previous scenario is paid in full: close it, and it takes no more money.
        var closed = _paidInFullLoan;
        ((int)(await services.LoanApi.PostAsync($"/v1/loans/{closed}/closure", null)).StatusCode).Should().Be(200);
        var unknown = Guid.Parse("0190a1b2-0000-7000-8000-0000000000ff");
        var draft = Guid.Parse((await Json(await PostLoan()))["id"]!.GetValue<string>());

        var onClosed = await Pay(closed, "50.00");
        var onUnknown = await Pay(unknown, "60.00");
        var onDraft = await Pay(draft, "70.00");

        var closedResult = await AwaitStatus(onClosed, "REFUNDED");
        var unknownResult = await AwaitStatus(onUnknown, "REFUNDED");
        var draftResult = await AwaitStatus(onDraft, "REFUNDED");

        closedResult["reason"]!.GetValue<string>().Should().Be("LOAN_CLOSED");
        closedResult["refunded"]!["amount"]!.GetValue<string>().Should().Be("50.00");
        unknownResult["reason"]!.GetValue<string>().Should().Be("NOT_FOUND");
        draftResult["reason"]!.GetValue<string>().Should().Be("LOAN_CLOSED");
        Text("SELECT status FROM payments.refunds WHERE payment_id = @p", onClosed).Should().Be("ISSUED");
        // Nothing was applied: the draft loan is untouched.
        (await LoanOf(draft))["outstanding"]!["amount"]!.GetValue<string>().Should().Be("1200.00");

        var events = PaymentEvents(onUnknown, 2);
        events.Keys.Should().BeEquivalentTo(["payment.RefundIssued.v1", "payment.PaymentRefunded.v1"]);
        events["payment.PaymentRefunded.v1"]["data"]!["reason"]!.GetValue<string>().Should().Be("NOT_FOUND");
    }

    [Fact]
    [Order(4)]
    public async Task stopping_loan_service_mid_saga_is_recovered_by_a_resend_and_the_loan_is_charged_once()
    {
        var loanId = await ActiveLoan();
        await services.StopLoan();

        var paymentId = await Pay(loanId, "100.00");
        var commandId = Guid.Parse(Text("SELECT CAST(command_id AS text) FROM payments.payment_sagas WHERE payment_id = @p", paymentId));
        // With nobody to answer, the sweeper resends the same command at least once.
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (Count("SELECT attempts FROM payments.payment_sagas WHERE payment_id = @p", paymentId) < 2)
        {
            DateTime.UtcNow.Should().BeBefore(deadline, "the sweeper resends the command");
            await Task.Delay(300);
        }

        (await Payment(paymentId))["status"]!.GetValue<string>().Should().Be("AWAITING_LOAN");
        Text("SELECT CAST(command_id AS text) FROM payments.payment_sagas WHERE payment_id = @p", paymentId)
            .Should().Be(commandId.ToString(), "a resend keeps the command id");

        await services.StartLoan();
        var completed = await AwaitStatus(paymentId, "COMPLETED");

        completed["applied"]!["amount"]!.GetValue<string>().Should().Be("100.00");
        // Exactly once: one payment's worth off the balance, and one inbox row for the command however often it was sent.
        (await LoanOf(loanId))["outstanding"]!["amount"]!.GetValue<string>().Should().Be("1106.00");
        Count("SELECT count(*) FROM inbox WHERE message_id = @p", commandId).Should().Be(1);
        Count("SELECT count(*) FROM outbox WHERE aggregate_id = @p AND event_type = 'loan.PaymentApplied.v1'", loanId).Should().Be(1);
        Count("SELECT count(*) FROM outbox WHERE aggregate_id = @p AND event_type = 'loan.PaymentAppliedToLoan.v1'", loanId).Should().Be(1);
        PaymentEvents(paymentId, 1).Keys.Should().BeEquivalentTo(["payment.PaymentCompleted.v1"]);
    }
}
