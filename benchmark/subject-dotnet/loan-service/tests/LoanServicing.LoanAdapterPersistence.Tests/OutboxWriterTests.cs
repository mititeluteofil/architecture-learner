using System.Text.Json.Nodes;
using FluentAssertions;
using Json.Schema;
using LoanServicing.LoanDomain.Event;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanAdapterPersistence.Tests;

public class OutboxWriterTests
{
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private readonly JdbcClient _jdbc = PostgresSupport.Jdbc();
    private readonly OutboxWriter _writer;

    public OutboxWriterTests()
    {
        _writer = new OutboxWriter(_jdbc, new FixedClock(DateTimeOffset.Parse("2024-05-01T10:00:00Z", global::System.Globalization.CultureInfo.InvariantCulture)));
        _jdbc.Update("TRUNCATE outbox");
    }

    private sealed record Row(string Type, string Payload, string AggregateId, DateTimeOffset OccurredAt);

    private List<Row> Rows() => _jdbc.Query(
        "SELECT event_type, payload::text AS payload, aggregate_id::text AS aggregate_id, occurred_at FROM outbox ORDER BY occurred_at",
        null,
        rs => new Row(rs.GetString(0), rs.GetString(1), rs.GetString(2), rs.GetFieldValue<DateTimeOffset>(3)));

    private static List<LoanEvent> AllEventTypes()
    {
        var events = new List<LoanEvent>();
        // originated, activated, delinquent
        events.AddRange(LoanFixtures.Delinquent().PullEvents());
        // delinquent, cured, payment applied
        events.AddRange(LoanFixtures.Cured().PullEvents());
        // payment applied, paid in full, closed
        events.AddRange(LoanFixtures.Closed().PullEvents());
        return events;
    }

    private static JsonSchema Schema(string name) => JsonSchema.FromText(File.ReadAllText(Path.Combine(PostgresSupport.Schemas, name + ".v1.json")));

    private static readonly EvaluationOptions Strict = new() { OutputFormat = OutputFormat.List, RequireFormatValidation = true };

    [Fact]
    public void every_event_type_matches_its_schema()
    {
        _writer.Publish(AllEventTypes());

        var seen = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Row row in Rows())
        {
            string name = row.Type.Replace("loan.", string.Empty, StringComparison.Ordinal).Replace(".v1", string.Empty, StringComparison.Ordinal);
            File.Exists(Path.Combine(PostgresSupport.Schemas, name + ".v1.json")).Should().BeTrue("a schema for " + row.Type);
            EvaluationResults result = Schema(name).Evaluate(JsonNode.Parse(row.Payload), Strict);
            result.IsValid.Should().BeTrue(row.Type + " " + row.Payload);
            seen.Add(row.Type);
        }

        seen.Should().Equal(
            "loan.LoanActivated.v1", "loan.LoanClosed.v1", "loan.LoanCured.v1", "loan.LoanDelinquent.v1",
            "loan.LoanOriginated.v1", "loan.LoanPaidInFull.v1", "loan.PaymentApplied.v1");
    }

    [Fact]
    public void a_schema_rejects_an_invalid_payload()
    {
        Schema("PaymentApplied").Evaluate(JsonNode.Parse("{\"loanId\":\"x\",\"unexpected\":1}"), Strict).IsValid.Should().BeFalse();
    }

    [Fact]
    public void events_of_one_save_keep_their_order_with_distinct_timestamps()
    {
        Loan loan = LoanFixtures.PaidInFull();
        IReadOnlyList<LoanEvent> events = loan.PullEvents();
        events.Should().HaveCount(4); // originated, activated, payment applied, paid in full
        _writer.Publish(events);

        List<Row> rows = Rows();
        rows.Select(r => r.Type).Should().Equal("loan.LoanOriginated.v1", "loan.LoanActivated.v1", "loan.PaymentApplied.v1", "loan.LoanPaidInFull.v1");
        rows.Select(r => r.OccurredAt).Should().OnlyHaveUniqueItems().And.BeInAscendingOrder();
        rows.Select(r => r.AggregateId).Should().OnlyContain(id => id == loan.Id.ToString());
    }
}
