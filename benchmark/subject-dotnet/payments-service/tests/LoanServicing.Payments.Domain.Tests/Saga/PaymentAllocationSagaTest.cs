using FluentAssertions;
using LoanServicing.Payments.Domain.Model;
using LoanServicing.Payments.Domain.Saga;
using static LoanServicing.Payments.Domain.Saga.SagaInput;

namespace LoanServicing.Payments.Domain.Tests.Saga;

public class PaymentAllocationSagaTest
{
    private static readonly Currency Eur = Currency.GetInstance("EUR");
    private static readonly DateTimeOffset T0 = DateTimeOffset.Parse("2030-01-15T10:00:00Z");
    private static readonly SagaPolicy Policy = new(TimeSpan.FromMinutes(5), 3);
    private static readonly Money Amount = EurOf("150");

    private readonly PaymentAllocationSaga _fresh = PaymentAllocationSaga.Begin(
        PaymentId.NewId(), new LoanId(Guid.NewGuid()), Amount);

    private readonly CommandId _command;

    public PaymentAllocationSagaTest()
    {
        _command = _fresh.CommandId;
    }

    private static Money EurOf(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    private LoanApplied AppliedInFull() => new(_command, Amount, Money.Zero(Eur));

    private LoanApplied AppliedWithExcess() => new(_command, EurOf("100"), EurOf("50"));

    private LoanRejected Rejected() => new(_command, RejectionReason.LOAN_CLOSED);

    private PaymentAllocationSaga Awaiting() => _fresh.Handle(new Start(T0), Policy).Saga;

    private PaymentAllocationSaga Failed()
    {
        var saga = Awaiting();
        var now = T0;
        for (var i = 0; i <= Policy.MaxResends; i++)
        {
            now += Policy.Timeout;
            saga = saga.Handle(new TimerFired(now), Policy).Saga;
        }

        saga.State.Should().BeOfType<SagaState.Failed>();
        return saga;
    }

    // ---- every state x every input ---------------------------------------------------------------------------

    private Dictionary<string, PaymentAllocationSaga> EveryState()
    {
        var baseSaga = Awaiting();
        PaymentAllocationSaga In(SagaState state, Money? applied, Money? excess, RejectionReason? rejection) =>
            new(baseSaga.Id, baseSaga.PaymentId, baseSaga.LoanId, Amount, _command, state, 0, null, 0, applied,
                excess, rejection, null);

        return new Dictionary<string, PaymentAllocationSaga>
        {
            ["Received"] = _fresh,
            ["AwaitingLoan"] = Awaiting(),
            ["Applied"] = In(new SagaState.Applied(), Amount, Money.Zero(Eur), null),
            ["RefundPending(EXCESS)"] = In(new SagaState.RefundPending(RefundCause.EXCESS), EurOf("100"), EurOf("50"), null),
            ["RefundPending(REJECTED)"] = In(new SagaState.RefundPending(RefundCause.REJECTED), null, null, RejectionReason.LOAN_CLOSED),
            ["Completed"] = In(new SagaState.Completed(), Amount, Money.Zero(Eur), null),
            ["Refunded"] = In(new SagaState.Refunded(), null, null, RejectionReason.LOAN_CLOSED),
            ["Failed"] = Failed(),
        };
    }

    private Dictionary<string, SagaInput> EveryInput() => new()
    {
        ["Start"] = new Start(T0),
        ["LoanApplied(full)"] = AppliedInFull(),
        ["LoanApplied(excess)"] = AppliedWithExcess(),
        ["LoanRejected"] = Rejected(),
        ["Settle"] = new Settle(),
        ["RefundDone"] = new RefundDone(),
        ["TimerFired(expired)"] = new TimerFired(T0 + TimeSpan.FromHours(1)),
    };

    /// <summary>What a (state, input) pair does; every pair that is not here must be ignored.</summary>
    private sealed record Expect(string State, string Step, Type Effect);

    private static Dictionary<string, Expect> Expectations() => new()
    {
        ["Received|Start"] = new("AWAITING_LOAN", "AWAITING_LOAN", typeof(SagaEffect.SendCommand)),
        ["AwaitingLoan|LoanApplied(full)"] = new("COMPLETED", "COMPLETED", typeof(SagaEffect.PublishCompleted)),
        ["AwaitingLoan|LoanApplied(excess)"] = new("REFUND_PENDING", "REFUND_EXCESS", typeof(SagaEffect.RequestRefund)),
        ["AwaitingLoan|LoanRejected"] = new("REFUND_PENDING", "REFUND_REJECTED", typeof(SagaEffect.RequestRefund)),
        ["AwaitingLoan|TimerFired(expired)"] = new("AWAITING_LOAN", "AWAITING_LOAN", typeof(SagaEffect.SendCommand)),
        ["Applied|Settle"] = new("COMPLETED", "COMPLETED", typeof(SagaEffect.PublishCompleted)),
        ["RefundPending(EXCESS)|RefundDone"] = new("COMPLETED", "COMPLETED", typeof(SagaEffect.PublishCompleted)),
        ["RefundPending(REJECTED)|RefundDone"] = new("REFUNDED", "REFUNDED", typeof(SagaEffect.PublishRefunded)),
        // A reply that arrives after the saga gave up is honoured: the money must not stay stuck.
        ["Failed|LoanApplied(full)"] = new("COMPLETED", "COMPLETED", typeof(SagaEffect.PublishCompleted)),
        ["Failed|LoanApplied(excess)"] = new("REFUND_PENDING", "REFUND_EXCESS", typeof(SagaEffect.RequestRefund)),
        ["Failed|LoanRejected"] = new("REFUND_PENDING", "REFUND_REJECTED", typeof(SagaEffect.RequestRefund)),
    };

    [Fact]
    public void EveryStateMeetsEveryInput()
    {
        var expectations = Expectations();
        var states = EveryState();
        var inputs = EveryInput();
        var checkedCells = 0;
        foreach (var (stateName, saga) in states)
        {
            foreach (var (inputName, input) in inputs)
            {
                var key = $"{stateName}|{inputName}";
                var transition = saga.Handle(input, Policy);
                if (!expectations.TryGetValue(key, out var expected))
                {
                    transition.Changed.Should().BeFalse($"{key} is ignored");
                    transition.Saga.Should().Be(saga, key);
                    transition.Effects.Should().BeEmpty(key);
                }
                else
                {
                    transition.Changed.Should().BeTrue(key);
                    transition.Saga.State.Code.Should().Be(expected.State, key);
                    transition.Saga.State.Step.Should().Be(expected.Step, key);
                    transition.Effects.Should().HaveCount(1, key);
                    transition.Effects[0].Should().BeOfType(expected.Effect, key);
                }

                checkedCells++;
            }
        }

        checkedCells.Should().Be(8 * 7);
        foreach (var key in expectations.Keys)
        {
            var parts = key.Split('|');
            states.Should().ContainKey(parts[0]);
            inputs.Should().ContainKey(parts[1]);
        }
    }

    // ---- the three paths -------------------------------------------------------------------------------------

    [Fact]
    public void AnExactPaymentCompletes()
    {
        var started = _fresh.Handle(new Start(T0), Policy);
        started.Effects.Should().Equal(new SagaEffect.SendCommand());
        started.Saga.Deadline.Should().Be(T0 + Policy.Timeout);

        var replied = started.Saga.Handle(AppliedInFull(), Policy);

        replied.Saga.State.Should().Be(new SagaState.Completed());
        replied.Effects.Should().Equal(new SagaEffect.PublishCompleted(Amount, Money.Zero(Eur)));
        replied.Saga.Deadline.Should().BeNull();
    }

    [Fact]
    public void AnOverpaymentRefundsTheExcessAndThenCompletes()
    {
        var replied = Awaiting().Handle(AppliedWithExcess(), Policy);

        replied.Saga.State.Should().Be(new SagaState.RefundPending(RefundCause.EXCESS));
        replied.Effects.Should().Equal(new SagaEffect.RequestRefund(EurOf("50"), RefundCause.EXCESS));
        replied.Saga.Applied.Should().Be(EurOf("100"));
        replied.Saga.Excess.Should().Be(EurOf("50"));

        var refunded = replied.Saga.Handle(new RefundDone(), Policy);

        refunded.Saga.State.Should().Be(new SagaState.Completed());
        refunded.Effects.Should().Equal(new SagaEffect.PublishCompleted(EurOf("100"), EurOf("50")));
    }

    [Fact]
    public void ARejectionRefundsTheWholeAmountAndEndsRefunded()
    {
        var replied = Awaiting().Handle(new LoanRejected(_command, RejectionReason.NOT_FOUND), Policy);

        replied.Saga.State.Should().Be(new SagaState.RefundPending(RefundCause.REJECTED));
        replied.Effects.Should().Equal(new SagaEffect.RequestRefund(Amount, RefundCause.REJECTED));

        var refunded = replied.Saga.Handle(new RefundDone(), Policy);

        refunded.Saga.State.Should().Be(new SagaState.Refunded());
        refunded.Effects.Should().Equal(new SagaEffect.PublishRefunded(Amount, RejectionReason.NOT_FOUND));
    }

    // ---- timeouts --------------------------------------------------------------------------------------------

    [Fact]
    public void ATimeoutResendsTheSameCommandThreeTimesAndThenFails()
    {
        var saga = Awaiting();
        var now = T0;

        for (var resend = 1; resend <= 3; resend++)
        {
            now += Policy.Timeout;
            var transition = saga.Handle(new TimerFired(now), Policy);
            transition.Effects.Should().Equal(new SagaEffect.SendCommand());
            saga = transition.Saga;
            saga.Attempts.Should().Be(resend);
            saga.CommandId.Should().Be(_command, "a resend keeps the command id");
            saga.State.Should().Be(new SagaState.AwaitingLoan());
            saga.Deadline.Should().Be(now + Policy.Timeout);
        }

        var giveUp = saga.Handle(new TimerFired(now + Policy.Timeout), Policy);

        giveUp.Saga.State.Should().Be(new SagaState.Failed());
        giveUp.Saga.Failure.Should().Contain("3 resend");
        giveUp.Saga.Deadline.Should().BeNull();
        giveUp.Effects.Should().ContainSingle().Which.Should().BeOfType<SagaEffect.GiveUp>();
    }

    [Fact]
    public void ATimerBeforeTheDeadlineDoesNothing()
    {
        var early = Awaiting().Handle(new TimerFired(T0 + Policy.Timeout - TimeSpan.FromSeconds(1)), Policy);

        early.Changed.Should().BeFalse();
        early.Effects.Should().BeEmpty();
    }

    // ---- duplicate, late and foreign replies -----------------------------------------------------------------

    [Fact]
    public void ADuplicateReplyIsIgnored()
    {
        var afterFirst = Awaiting().Handle(AppliedWithExcess(), Policy).Saga;

        var duplicate = afterFirst.Handle(AppliedWithExcess(), Policy);

        duplicate.Changed.Should().BeFalse();
        duplicate.Saga.Should().Be(afterFirst);
        duplicate.Effects.Should().BeEmpty();
    }

    [Fact]
    public void ARejectionAfterAnApplicationIsIgnoredAndTheOtherWayAround()
    {
        var completed = Awaiting().Handle(AppliedInFull(), Policy).Saga;
        completed.Handle(Rejected(), Policy).Changed.Should().BeFalse();

        var refunding = Awaiting().Handle(Rejected(), Policy).Saga;
        refunding.Handle(AppliedInFull(), Policy).Changed.Should().BeFalse();
        refunding.State.Should().Be(new SagaState.RefundPending(RefundCause.REJECTED));
    }

    [Fact]
    public void AReplyForAnotherCommandIsIgnoredInEveryStateThatListens()
    {
        var other = CommandId.NewId();
        SagaInput[] foreign =
        [
            new LoanApplied(other, Amount, Money.Zero(Eur)),
            new LoanRejected(other, RejectionReason.LOAN_CLOSED),
        ];

        foreach (var saga in new[] { Awaiting(), Failed() })
        {
            foreach (var input in foreign)
            {
                saga.Handle(input, Policy).Changed.Should().BeFalse($"{saga.State} {input}");
            }
        }
    }

    [Fact]
    public void ALateReplyAfterFailedIsHonoured()
    {
        var late = Failed().Handle(AppliedWithExcess(), Policy);

        late.Saga.State.Should().Be(new SagaState.RefundPending(RefundCause.EXCESS));
        late.Effects.Should().Equal(new SagaEffect.RequestRefund(EurOf("50"), RefundCause.EXCESS));
        late.Saga.Failure.Should().NotBeNull("the failure stays on record");
    }

    [Fact]
    public void ATimerAfterFailedDoesNotResendAgain()
    {
        var transition = Failed().Handle(new TimerFired(T0 + TimeSpan.FromDays(1)), Policy);

        transition.Changed.Should().BeFalse();
    }

    // ---- persistence helpers ---------------------------------------------------------------------------------

    [Fact]
    public void StateRoundTripsThroughItsStoredColumns()
    {
        SagaState[] states =
        [
            new SagaState.Received(), new SagaState.AwaitingLoan(), new SagaState.Applied(),
            new SagaState.RefundPending(RefundCause.EXCESS), new SagaState.RefundPending(RefundCause.REJECTED),
            new SagaState.Completed(), new SagaState.Refunded(), new SagaState.Failed(),
        ];
        foreach (var state in states)
        {
            SagaState.Of(state.Code, state.Step).Should().Be(state);
        }
    }

    [Fact]
    public void TheVersionIsCarriedThroughTransitions()
    {
        var loaded = _fresh.WithVersion(7);

        loaded.Handle(new Start(T0), Policy).Saga.Version.Should().Be(7);
    }

    // ---- closed hierarchy guard ------------------------------------------------------------------------------

    [Fact]
    public void SagaStateHasExactlyTheSevenSealedSubtypes()
    {
        var subtypes = typeof(SagaState).Assembly.GetTypes()
            .Where(t => t != typeof(SagaState) && typeof(SagaState).IsAssignableFrom(t))
            .ToList();

        subtypes.Select(t => t.Name).Should().BeEquivalentTo(
            "Received", "AwaitingLoan", "Applied", "RefundPending", "Completed", "Refunded", "Failed");
        subtypes.Should().OnlyContain(t => t.IsSealed);
        typeof(SagaState).GetConstructors(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Should().BeEmpty("no subtype can exist outside SagaState");
    }
}
