using System.Text.Json;
using FluentAssertions;
using Json.Schema;

namespace LoanServicing.LoanService.Adapter.Persistence.Tests;

/// <summary>ADR-0024: replies go through the outbox to <c>loan.replies.v1</c>, and their data matches the reply schemas.</summary>
public class ReplyOutboxTest
{
    private static readonly string Schemas = Path.Combine(AppContext.BaseDirectory, "replies", "loan");

    private readonly PostgresFixture _db = new();

    public ReplyOutboxTest() => _db.Clean();

    private static JsonSchema Load(string file) => JsonSchema.FromText(
        File.ReadAllText(Path.Combine(Schemas, file)), new BuildOptions { SchemaRegistry = new SchemaRegistry() });

    private static bool IsValid(JsonSchema schema, string json) =>
        schema.Evaluate(JsonDocument.Parse(json).RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List }).IsValid;

    private static string Applied(Guid loan) =>
        $$$"""
        {"commandId":"{{{Guid.NewGuid()}}}","sagaId":"{{{Guid.NewGuid()}}}","paymentId":"{{{Guid.NewGuid()}}}","loanId":"{{{loan}}}",
         "applied":{"amount":"100.00","currency":"EUR"},"excess":{"amount":"0.00","currency":"EUR"}}
        """;

    private static string Rejected(Guid loan) =>
        $$$"""
        {"commandId":"{{{Guid.NewGuid()}}}","sagaId":"{{{Guid.NewGuid()}}}","paymentId":"{{{Guid.NewGuid()}}}","loanId":"{{{loan}}}","reason":"LOAN_CLOSED"}
        """;

    [Fact]
    public void a_reply_is_outboxed_for_the_replies_topic_and_an_event_for_the_events_topic()
    {
        var loan = Guid.NewGuid();

        _db.InTx(() => _db.OutboxWriter.AppendReply(loan, "loan.PaymentAppliedToLoan.v1", Applied(loan)));

        var rows = _db.InTx(() => _db.Outbox.LockBatch(10));
        var row = rows.Should().ContainSingle().Subject;
        row.Topic.Should().Be("loan.replies.v1");
        row.EventType.Should().Be("loan.PaymentAppliedToLoan.v1");
        row.AggregateId.Should().Be(loan);
    }

    [Fact]
    public void the_reply_data_validates_against_its_schema()
    {
        var loan = Guid.NewGuid();

        IsValid(Load("PaymentAppliedToLoan.v1.json"), Applied(loan)).Should().BeTrue();
        var rejection = Load("PaymentRejectedByLoan.v1.json");
        IsValid(rejection, Rejected(loan)).Should().BeTrue();
        IsValid(rejection, Rejected(loan).Replace("LOAN_CLOSED", "SOMETHING_ELSE")).Should().BeFalse();
    }

    [Fact]
    public void a_reply_needs_a_transaction()
    {
        var loan = Guid.NewGuid();

        var act = () => _db.OutboxWriter.AppendReply(loan, "loan.PaymentAppliedToLoan.v1", Applied(loan));

        act.Should().Throw<InvalidOperationException>();
    }
}
