using System.Text.Json.Nodes;
using FluentAssertions;
using Json.Schema;
using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Model;
using static LoanServicing.PaymentsApplication.Port.Out.IOutboxStore;
using static LoanServicing.PaymentsApplication.Port.Out.IPaymentMessagePublisher;

namespace LoanServicing.PaymentsAdapterPersistence.Tests;

/// <summary>Outbox rows hold the data shapes of contracts/events/payments (ADR-0021), keyed by the loan (ADR-0020).</summary>
public class OutboxWriterTests
{
    private static readonly Currency Eur = Currency.GetInstance("EUR");
    private static readonly EvaluationOptions Strict = new() { OutputFormat = OutputFormat.List, RequireFormatValidation = true };

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private readonly JdbcClient _jdbc = PostgresSupport.Jdbc();
    private readonly OutboxWriter _writer;

    public OutboxWriterTests()
    {
        _writer = new OutboxWriter(_jdbc, new FixedClock(DateTimeOffset.Parse("2030-01-10T10:00:00Z", global::System.Globalization.CultureInfo.InvariantCulture)));
        _jdbc.Update("DELETE FROM outbox");
    }

    private static Money EurOf(string amount) => new(decimal.Parse(amount, global::System.Globalization.CultureInfo.InvariantCulture), Eur);

    [Fact]
    public void every_message_type_matches_its_schema_and_is_keyed_by_the_loan()
    {
        var loan = new LoanId(Guid.NewGuid());
        var saga = SagaId.NewId();
        var payment = PaymentId.NewId();
        var messages = new List<PaymentMessage>
        {
            new ApplyPaymentToLoan(saga, Guid.NewGuid(), payment, loan, EurOf("100.00"), new DateOnly(2030, 1, 10)),
            new RefundRequested(RefundId.NewId(), saga, payment, loan, EurOf("20.00"), RefundReason.EXCESS),
            new PaymentCompleted(payment, saga, loan, EurOf("100.00"), EurOf("80.00"), EurOf("20.00")),
            new PaymentRefunded(payment, saga, loan, EurOf("100.00"), RejectionReason.LOAN_CLOSED),
        };
        messages.ForEach(_writer.Publish);

        var rows = _jdbc.Query(
            "SELECT aggregate_id::text AS aggregate_id, event_type, payload::text AS payload FROM outbox ORDER BY event_type",
            null,
            rs => new[] { rs.GetString(0), rs.GetString(1), rs.GetString(2) });
        rows.Should().HaveCount(4);
        var types = new List<string>();
        foreach (string[] row in rows)
        {
            types.Add(row[1]);
            row[0].Should().Be(loan.ToString());
            string file = row[1][(row[1].IndexOf('.', StringComparison.Ordinal) + 1)..] + ".json";
            var schema = JsonSchema.FromText(File.ReadAllText(Path.Combine(PostgresSupport.Schemas, file)));
            schema.Evaluate(JsonNode.Parse(row[2]), Strict).IsValid.Should().BeTrue(row[1] + " " + row[2]);
        }

        types.Should().BeEquivalentTo(
            "payments.ApplyPaymentToLoan.v1", "payments.RefundRequested.v1",
            "payments.PaymentCompleted.v1", "payments.PaymentRefunded.v1");
    }

    [Fact]
    public void the_relay_store_hands_out_rows_in_order_and_commits_what_was_published()
    {
        var loan = new LoanId(Guid.NewGuid());
        _writer.Publish(new RefundRequested(RefundId.NewId(), SagaId.NewId(), PaymentId.NewId(), loan, EurOf("1.00"), RefundReason.EXCESS));
        var store = new JdbcOutboxStore(_jdbc, PostgresSupport.Transaction());
        var seen = new List<OutboxMessage>();

        store.RelayBatch(10, (batch, outcomes) =>
        {
            seen.AddRange(batch);
            foreach (OutboxMessage m in batch)
            {
                outcomes.Published(m.Id);
            }
        });
        store.RelayBatch(10, (batch, outcomes) => seen.AddRange(batch));

        seen.Should().HaveCount(1);
        _jdbc.Single("SELECT count(*) FROM outbox WHERE published_at IS NOT NULL", null, rs => rs.GetInt64(0)).Should().Be(1L);
    }
}
