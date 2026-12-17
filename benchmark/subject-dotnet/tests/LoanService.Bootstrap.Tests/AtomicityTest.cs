using FluentAssertions;
using LoanServicing.LoanService.Adapter.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanService.Bootstrap.Tests;

/// <summary>
/// ADR-0020: the loan and its events are written together or not at all. Each failure is a real database error,
/// made by a temporary constraint that rejects exactly one kind of row, with the real wiring over HTTP.
/// </summary>
public sealed class AtomicityTest : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly ApiClient _api;
    private readonly LoanDatabase _db;

    public AtomicityTest(WebApplicationFactory<Program> factory)
    {
        _api = new ApiClient(factory.CreateClient());
        _db = factory.Services.GetRequiredService<LoanDatabase>();
    }

    private long OutboxRows(Guid loanId, string type) =>
        _db.Single("SELECT count(*) FROM outbox WHERE aggregate_id = @id AND event_type = @type", rs => rs.GetInt64(0),
            ("id", loanId), ("type", type));

    private long Count(string table) => _db.Single($"SELECT count(*) FROM {table}", rs => rs.GetInt64(0));

    private async Task WithConstraint(string table, string name, string check, Func<Task> body)
    {
        // NOT VALID: existing rows are not checked, new and updated rows are.
        _db.Update($"ALTER TABLE {table} ADD CONSTRAINT {name} CHECK ({check}) NOT VALID");
        try
        {
            await body();
        }
        finally
        {
            _db.Update($"ALTER TABLE {table} DROP CONSTRAINT {name}");
        }
    }

    [Fact]
    public async Task if_the_save_fails_no_outbox_row_is_written()
    {
        var loan = await _api.Originate();
        var id = ApiClient.IdOf(loan);

        await WithConstraint("loans", "reject_active", "state <> 'ACTIVE'", async () =>
            (await ApiClient.StatusOf(_api.Activate(loan))).Should().BeGreaterThanOrEqualTo(500));

        OutboxRows(id, "loan.LoanActivated.v1").Should().Be(0);
        OutboxRows(id, "loan.LoanOriginated.v1").Should().Be(1);
        (await ApiClient.StateOf(await _api.Get(loan))).Should().Be("DRAFT");
    }

    [Fact]
    public async Task if_the_outbox_insert_fails_the_loan_is_not_saved()
    {
        var loan = await _api.Originate();
        var id = ApiClient.IdOf(loan);

        await WithConstraint("outbox", "reject_activated", "event_type <> 'loan.LoanActivated.v1'", async () =>
            (await ApiClient.StatusOf(_api.Activate(loan))).Should().BeGreaterThanOrEqualTo(500));

        (await ApiClient.StateOf(await _api.Get(loan))).Should().Be("DRAFT", "loan state after the rollback");
        _db.Single("SELECT version FROM loans WHERE id = @id", rs => rs.GetInt64(0), ("id", id)).Should().Be(1);
        OutboxRows(id, "loan.LoanActivated.v1").Should().Be(0);

        // Once the fault is gone the same request succeeds: nothing was left half done.
        ((int)(await _api.Activate(loan)).StatusCode).Should().Be(200);
        OutboxRows(id, "loan.LoanActivated.v1").Should().Be(1);
    }

    [Fact]
    public async Task a_rejected_origination_leaves_neither_loan_nor_events()
    {
        var loansBefore = Count("loans");
        var outboxBefore = Count("outbox");

        var response = await _api.Send(HttpMethod.Post, "/v1/loans", Guid.NewGuid().ToString(),
            $$"""
            {"borrowerId":"{{ApiClient.Borrower}}","principal":{"amount":"1200.00","currency":"EUR"},
             "annualRatePercent":5.12345,"termMonths":12,"firstDueDate":"2099-01-01"}
            """);

        ((int)response.StatusCode).Should().Be(400);
        (await ApiClient.Body(response))["code"]!.GetValue<string>().Should().Be("validation");
        Count("loans").Should().Be(loansBefore);
        Count("outbox").Should().Be(outboxBefore);
    }

    [Fact]
    public async Task a_replayed_request_writes_its_events_once()
    {
        var loan = await _api.Originate();
        await _api.Activate(loan);
        var key = Guid.NewGuid().ToString();

        await _api.Pay(loan, key, "100.00");
        await _api.Pay(loan, key, "100.00");

        OutboxRows(ApiClient.IdOf(loan), "loan.PaymentApplied.v1").Should().Be(1);
    }
}
