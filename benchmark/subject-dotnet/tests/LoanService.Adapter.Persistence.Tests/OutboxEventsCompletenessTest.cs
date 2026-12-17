using FluentAssertions;
using LoanServicing.LoanService.Domain.Event;

namespace LoanServicing.LoanService.Adapter.Persistence.Tests;

/// <summary>
/// Java's switch over the sealed <c>LoanEvent</c> does not compile until every event is mapped. C# cannot check
/// that, so this test enumerates the concrete events instead (as ProblemDetailsMappingCompletenessTest does).
/// </summary>
public class OutboxEventsCompletenessTest
{
    [Fact]
    public void every_concrete_loan_event_has_an_outbox_mapping()
    {
        var events = typeof(LoanEvent).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false } && t.IsSubclassOf(typeof(LoanEvent)))
            .ToList();
        events.Should().HaveCount(7);

        foreach (var type in events)
        {
            var instance = (LoanEvent)Samples.Of(type);
            var mapped = OutboxEvents.Map(instance);
            mapped.Type.Should().Be($"loan.{type.Name}.v1");
            mapped.Data["loanId"]!.GetValue<string>().Should().Be(instance.LoanId.Value.ToString());
        }
    }

    [Fact]
    public void an_unknown_event_is_unreachable()
    {
        var act = () => OutboxEvents.Map(null!);
        act.Should().Throw<System.Diagnostics.UnreachableException>();
    }
}
