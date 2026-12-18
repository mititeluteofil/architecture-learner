using FluentAssertions;
using LoanServicing.LoanService.Adapter.Persistence;
using LoanServicing.LoanService.Bootstrap.Tests.Contract;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanService.Bootstrap.Tests;

/// <summary>ADR-0024: a command that can never be handled is not retried for ever; it lands on <c>loan.commands.v1.dlt</c>.</summary>
public sealed class CommandDeadLetterTest : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly LoanDatabase _db;
    private readonly KafkaContractMessaging _topics = new(TestInfrastructure.KafkaBootstrapServers());

    public CommandDeadLetterTest(WebApplicationFactory<Program> factory)
    {
        _ = factory.CreateClient();
        _db = factory.Services.GetRequiredService<LoanDatabase>();
    }

    private long Count(string sql) => _db.Single(sql, rs => rs.GetInt64(0));

    [Fact]
    public void a_malformed_command_is_dead_lettered_without_a_reply_or_an_inbox_row()
    {
        _topics.Mark("loan.commands.v1.dlt");
        var repliesBefore = Count("SELECT count(*) FROM outbox WHERE topic = 'loan.replies.v1'");
        var inboxBefore = Count("SELECT count(*) FROM inbox");

        _topics.Send("loan.commands.v1", "this is not a command", "poison-key");

        _topics.Receive("loan.commands.v1.dlt", TimeSpan.FromSeconds(30)).Should().Be("this is not a command");
        Count("SELECT count(*) FROM outbox WHERE topic = 'loan.replies.v1'").Should().Be(repliesBefore);
        Count("SELECT count(*) FROM inbox").Should().Be(inboxBefore);
    }
}
