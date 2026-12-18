using System.Globalization;
using FluentAssertions;
using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;
using static LoanServicing.PaymentsDomain.Saga.SagaEffect;
using static LoanServicing.PaymentsDomain.Saga.SagaInput;
using static LoanServicing.PaymentsDomain.Saga.SagaState;

namespace LoanServicing.PaymentsDomain.Tests.Saga;

/// <summary>The table of ADR-0023: one test per row, then every other state and input pair must change nothing.</summary>
public class PaymentAllocationSagaTests
{
    private static readonly Currency Eur = Currency.GetInstance("EUR");

    private static Money EurOf(string amount) => new(decimal.Parse(amount, CultureInfo.InvariantCulture), Eur);

    private static readonly LoanApplied Full = new(EurOf("100.00"), EurOf("0.00"));
    private static readonly LoanApplied Overpaid = new(EurOf("80.00"), EurOf("20.00"));
    private static readonly LoanRejected Rejected = new(RejectionReason.LOAN_CLOSED);

    public static TheoryData<RejectionReason> RejectionReasons => new(Enum.GetValues<RejectionReason>());

    public static TheoryData<RefundReason> RefundReasons => new(Enum.GetValues<RefundReason>());

    // ---- Received ----

    [Fact]
    public void received_starts_and_sends_the_command()
    {
        Transition t = PaymentAllocationSaga.Handle(new Received(), new Start());

        t.Next.Should().Be(new AwaitingLoan(0));
        t.Effects.Should().Equal(new SendApplyCommand());
    }

    // ---- AwaitingLoan ----

    [Fact]
    public void applied_without_excess_completes()
    {
        Transition t = PaymentAllocationSaga.Handle(new AwaitingLoan(0), Full);

        t.Next.Should().Be(new Completed());
        t.Effects.Should().Equal(new RecordApplication(EurOf("100.00"), EurOf("0.00")), new PublishCompleted());
    }

    [Fact]
    public void applied_with_excess_waits_for_the_refund_of_the_excess()
    {
        Transition t = PaymentAllocationSaga.Handle(new AwaitingLoan(0), Overpaid);

        t.Next.Should().Be(new RefundPending(RefundReason.EXCESS, 0));
        t.Effects.Should().Equal(new RecordApplication(EurOf("80.00"), EurOf("20.00")),
            new RequestRefund(RefundReason.EXCESS));
    }

    [Theory]
    [MemberData(nameof(RejectionReasons))]
    public void rejected_refunds_the_whole_amount(RejectionReason reason)
    {
        Transition t = PaymentAllocationSaga.Handle(new AwaitingLoan(1), new LoanRejected(reason));

        t.Next.Should().Be(new RefundPending(RefundReason.REJECTED, 0));
        t.Effects.Should().Equal(new RecordRejection(reason), new RequestRefund(RefundReason.REJECTED));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void a_timeout_resends_up_to_three_times(int resends)
    {
        Transition t = PaymentAllocationSaga.Handle(new AwaitingLoan(resends), new SagaInput.Timeout());

        t.Next.Should().Be(new AwaitingLoan(resends + 1));
        t.Effects.Should().Equal(new SendApplyCommand());
    }

    [Fact]
    public void the_timeout_after_the_third_resend_fails_the_saga_and_alerts()
    {
        Transition t = PaymentAllocationSaga.Handle(new AwaitingLoan(3), new SagaInput.Timeout());

        t.Next.Should().Be(new Failed(Step.APPLY_TO_LOAN));
        t.Effects.Should().ContainSingle().Which.Should().BeOfType<RaiseAlert>()
            .Which.Step.Should().Be(Step.APPLY_TO_LOAN);
    }

    // ---- Applied (a state the saga only passes through) ----

    [Fact]
    public void applied_settles_by_itself()
    {
        PaymentAllocationSaga.Handle(new Applied(EurOf("5.00"), EurOf("0.00")), new Settle()).Next
            .Should().Be(new Completed());
        PaymentAllocationSaga.Handle(new Applied(EurOf("5.00"), EurOf("1.00")), new Settle()).Next
            .Should().Be(new RefundPending(RefundReason.EXCESS, 0));
    }

    // ---- RefundPending ----

    [Fact]
    public void an_excess_refund_that_succeeds_completes()
    {
        Transition t = PaymentAllocationSaga.Handle(new RefundPending(RefundReason.EXCESS, 1), new RefundSucceeded());

        t.Next.Should().Be(new Completed());
        t.Effects.Should().Equal(new PublishCompleted());
    }

    [Fact]
    public void a_full_refund_that_succeeds_ends_refunded()
    {
        Transition t = PaymentAllocationSaga.Handle(new RefundPending(RefundReason.REJECTED, 0), new RefundSucceeded());

        t.Next.Should().Be(new Refunded());
        t.Effects.Should().Equal(new PublishRefunded());
    }

    [Theory]
    [MemberData(nameof(RefundReasons))]
    public void a_failed_refund_is_retried_three_times(RefundReason reason)
    {
        for (int failures = 0; failures < 3; failures++)
        {
            Transition t = PaymentAllocationSaga.Handle(new RefundPending(reason, failures), new RefundFailed());

            t.Next.Should().Be(new RefundPending(reason, failures + 1));
            t.Effects.Should().BeEmpty();
        }
    }

    [Fact]
    public void the_fourth_failed_refund_fails_the_saga_and_alerts()
    {
        Transition excess = PaymentAllocationSaga.Handle(new RefundPending(RefundReason.EXCESS, 3), new RefundFailed());
        Transition full = PaymentAllocationSaga.Handle(new RefundPending(RefundReason.REJECTED, 3), new RefundFailed());

        excess.Next.Should().Be(new Failed(Step.REFUND_EXCESS));
        full.Next.Should().Be(new Failed(Step.REFUND_FULL));
        excess.Effects.Should().ContainSingle().Which.Should().BeOfType<RaiseAlert>();
        full.Effects.Should().ContainSingle().Which.Should().BeOfType<RaiseAlert>();
    }

    // ---- every other pair: a duplicate or late input changes nothing and is logged ----

    private static readonly SagaState[] States =
    [
        new Received(), new AwaitingLoan(0), new AwaitingLoan(3), new Applied(EurOf("1.00"), EurOf("0.00")),
        new RefundPending(RefundReason.EXCESS, 0), new RefundPending(RefundReason.REJECTED, 3), new Completed(),
        new Refunded(), new Failed(Step.APPLY_TO_LOAN), new Failed(Step.REFUND_FULL),
    ];

    private static readonly SagaInput[] Inputs =
    [
        new Start(), Full, Overpaid, Rejected, new SagaInput.Timeout(), new RefundSucceeded(), new RefundFailed(),
        new Settle(),
    ];

    /// <summary>The pairs above and nothing else.</summary>
    private static bool Handled(SagaState state, SagaInput input) => state switch
    {
        Received => input is Start,
        AwaitingLoan => input is LoanApplied or LoanRejected or SagaInput.Timeout,
        Applied => input is Settle,
        RefundPending => input is RefundSucceeded or RefundFailed,
        _ => false,
    };

    [Fact]
    public void every_other_state_and_input_pair_is_ignored_and_logged()
    {
        var wrong = new List<string>();
        int checkedPairs = 0;
        foreach (SagaState state in States)
        {
            foreach (SagaInput input in Inputs)
            {
                if (Handled(state, input))
                {
                    continue;
                }

                checkedPairs++;
                Transition t = PaymentAllocationSaga.Handle(state, input);
                if (!t.Next.Equals(state) || !t.IsIgnored || t.Effects.Count != 1 || t.Effects[0] is not Ignored)
                {
                    wrong.Add(state + " + " + input + " -> " + t);
                }
            }
        }

        wrong.Should().BeEmpty();
        checkedPairs.Should().BeGreaterThan(50);
    }

    [Fact]
    public void a_duplicate_reply_after_completion_changes_nothing()
    {
        SagaState state = PaymentAllocationSaga.Handle(new AwaitingLoan(0), Overpaid).Next;
        SagaState done = PaymentAllocationSaga.Handle(state, new RefundSucceeded()).Next;

        Transition duplicate = PaymentAllocationSaga.Handle(done, Overpaid);

        done.Should().Be(new Completed());
        duplicate.Next.Should().Be(done);
        duplicate.IsIgnored.Should().BeTrue();
    }

    [Fact]
    public void a_late_reply_after_failure_does_not_reopen_the_saga()
    {
        SagaState failed = PaymentAllocationSaga.Handle(new AwaitingLoan(3), new SagaInput.Timeout()).Next;

        Transition late = PaymentAllocationSaga.Handle(failed, Full);

        late.Next.Should().Be(new Failed(Step.APPLY_TO_LOAN));
        late.IsIgnored.Should().BeTrue();
    }

    [Fact]
    public void a_duplicate_rejection_while_the_refund_is_pending_is_ignored()
    {
        SagaState pending = PaymentAllocationSaga.Handle(new AwaitingLoan(0), Rejected).Next;

        Transition duplicate = PaymentAllocationSaga.Handle(pending, Rejected);

        duplicate.Next.Should().Be(pending);
        duplicate.IsIgnored.Should().BeTrue();
    }

    // ---- what is stored ----

    [Fact]
    public void the_stored_columns_restore_the_state()
    {
        SagaState[] storable =
        [
            new Received(), new AwaitingLoan(2), new RefundPending(RefundReason.EXCESS, 1),
            new RefundPending(RefundReason.REJECTED, 0), new Completed(), new Refunded(),
            new Failed(Step.APPLY_TO_LOAN), new Failed(Step.REFUND_EXCESS), new Failed(Step.REFUND_FULL),
        ];
        foreach (SagaState state in storable)
        {
            SagaState restored = PaymentAllocationSaga.Restore(PaymentAllocationSaga.NameOf(state),
                PaymentAllocationSaga.StepOf(state).ToString(), PaymentAllocationSaga.AttemptsOf(state));
            restored.Should().Be(state);
        }
    }

    [Fact]
    public void the_command_id_depends_only_on_the_saga_and_the_step()
    {
        SagaId saga = SagaId.NewId();

        PaymentAllocationSaga.CommandId(saga, Step.APPLY_TO_LOAN)
            .Should().Be(PaymentAllocationSaga.CommandId(saga, Step.APPLY_TO_LOAN))
            .And.NotBe(PaymentAllocationSaga.CommandId(saga, Step.REFUND_FULL))
            .And.NotBe(PaymentAllocationSaga.CommandId(SagaId.NewId(), Step.APPLY_TO_LOAN));
    }

    [Fact]
    public void the_command_id_is_the_javas_name_based_uuid()
    {
        // UUID.nameUUIDFromBytes("00000000-0000-0000-0000-000000000000:APPLY_TO_LOAN".getBytes(UTF_8)): MD5, version 3.
        Guid id = PaymentAllocationSaga.CommandId(new SagaId(Guid.Empty), Step.APPLY_TO_LOAN);

        id.Version.Should().Be(3);
        (id.ToByteArray(bigEndian: true)[8] & 0xC0).Should().Be(0x80);
    }

    [Fact]
    public void deadlines_follow_the_state()
    {
        PaymentAllocationSaga.DueIn(new AwaitingLoan(0)).Should().Be(TimeSpan.FromMinutes(5));
        PaymentAllocationSaga.DueIn(new RefundPending(RefundReason.EXCESS, 0)).Should().Be(TimeSpan.Zero);
        PaymentAllocationSaga.DueIn(new RefundPending(RefundReason.EXCESS, 2)).Should().Be(TimeSpan.FromSeconds(60));
        PaymentAllocationSaga.DueIn(new Completed()).Should().BeNull();
        PaymentAllocationSaga.DueIn(new Failed(Step.APPLY_TO_LOAN)).Should().BeNull();
    }
}
