using FluentAssertions;
using LoanServicing.PaymentsService.Domain.Model;
using LoanServicing.PaymentsService.Domain.Saga;
using static LoanServicing.PaymentsService.Domain.Saga.SagaAction;
using static LoanServicing.PaymentsService.Domain.Saga.SagaInput;
using static LoanServicing.PaymentsService.Domain.Saga.SagaState;

namespace LoanServicing.PaymentsService.Domain.Tests.Saga;

/// <summary>ADR-0023: every state against every input, then the paths and the duplicate, late and stale cases one by one.</summary>
public class PaymentAllocationSagaTest
{
    private static readonly Currency Eur = Currency.Of("EUR");
    private static readonly DateTimeOffset StartAt = DateTimeOffset.Parse("2026-03-01T10:00:00Z");
    private static readonly SagaPolicy Policy = new(TimeSpan.FromMinutes(5), 3);
    private static readonly Guid SagaId = Guid.Parse("0190a1b2-0000-7000-8000-0000000000a1");
    private static readonly Guid PaymentId = Guid.Parse("0190a1b2-0000-7000-8000-0000000000b1");
    private static readonly Guid LoanId = Guid.Parse("0190a1b2-0000-7000-8000-0000000000c1");
    private static readonly Guid Command = Guid.Parse("0190a1b2-0000-7000-8000-0000000000d1");
    private static readonly Guid Refund = PaymentAllocationSaga.RefundIdOf(SagaId);

    /// <summary>Past every deadline, so TimedOut is due.</summary>
    private static readonly DateTimeOffset Later = StartAt + TimeSpan.FromMinutes(10);

    private static Money EurOf(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    private static PaymentAllocationSaga NewSaga(SagaState state) =>
        PaymentAllocationSaga.Reconstitute(SagaId, PaymentId, LoanId, EurOf("100.00"), state, 3);

    private static AwaitingLoan Awaiting(int attempts) => new(Command, attempts, StartAt + Policy.Timeout);

    // ---- the matrix ----

    public sealed record Case(string Name, SagaState From, SagaInput Input, string ExpectedState, Type[] ExpectedActions)
    {
        public override string ToString() => Name;
    }

    private static Case Change(SagaState from, SagaInput input, string to, params Type[] actions) =>
        new($"{from.StateName} + {input.GetType().Name} -> {to}", from, input, to, actions);

    private static Case Ignored(SagaState from, SagaInput input) =>
        new($"{from.StateName} + {input.GetType().Name} ignored", from, input, from.StateName, []);

    public static IEnumerable<object[]> Matrix() => MatrixCases().Select(c => new object[] { c });

    private static List<Case> MatrixCases()
    {
        SagaState received = new Received();
        SagaState waiting = Awaiting(1);
        SagaState applied = new Applied(EurOf("100.00"), EurOf("0.00"));
        SagaState refundPending = new RefundPending(Refund, EurOf("20.00"), EurOf("80.00"), null);
        SagaState completed = new Completed(EurOf("100.00"), EurOf("0.00"));
        SagaState refunded = new Refunded(EurOf("100.00"), RejectionReason.LOAN_CLOSED);
        SagaState failed = new Failed("gave up");

        SagaInput start = new Start(Command);
        SagaInput loanApplied = new LoanApplied(Command, EurOf("100.00"), EurOf("0.00"));
        SagaInput loanRejected = new LoanRejected(Command, RejectionReason.NOT_FOUND);
        SagaInput refundIssued = new RefundIssued(Refund);
        SagaInput timedOut = new TimedOut();

        var send = typeof(SendApplyPaymentCommand);
        var done = typeof(PublishPaymentCompleted);
        var request = typeof(RequestRefund);

        return
        [
            // Received: only Start does anything.
            Change(received, start, "AWAITING_LOAN", send),
            Ignored(received, loanApplied), Ignored(received, loanRejected), Ignored(received, refundIssued),
            Ignored(received, timedOut),
            // AwaitingLoan: the reply or the timeout moves it on.
            Ignored(waiting, start),
            Change(waiting, loanApplied, "COMPLETED", done),
            Change(waiting, loanRejected, "REFUND_PENDING", request),
            Ignored(waiting, refundIssued),
            Change(waiting, timedOut, "AWAITING_LOAN", send),
            // Applied is transient: whatever arrives, it settles.
            Change(applied, start, "COMPLETED", done),
            Change(applied, loanApplied, "COMPLETED", done),
            Change(applied, loanRejected, "COMPLETED", done),
            Change(applied, refundIssued, "COMPLETED", done),
            Change(applied, timedOut, "COMPLETED", done),
            // RefundPending: only its own refund finishes it.
            Ignored(refundPending, start), Ignored(refundPending, loanApplied),
            Ignored(refundPending, loanRejected),
            Change(refundPending, refundIssued, "COMPLETED", done),
            Ignored(refundPending, timedOut),
            // The end states ignore everything: duplicates and late messages change nothing.
            Ignored(completed, start), Ignored(completed, loanApplied), Ignored(completed, loanRejected),
            Ignored(completed, refundIssued), Ignored(completed, timedOut),
            Ignored(refunded, start), Ignored(refunded, loanApplied), Ignored(refunded, loanRejected),
            Ignored(refunded, refundIssued), Ignored(refunded, timedOut),
            Ignored(failed, start), Ignored(failed, loanApplied), Ignored(failed, loanRejected),
            Ignored(failed, refundIssued), Ignored(failed, timedOut),
        ];
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public void EveryStateAgainstEveryInput(Case c)
    {
        var saga = NewSaga(c.From);

        var transition = saga.Handle(c.Input, Later, Policy);

        saga.State.StateName.Should().Be(c.ExpectedState);
        transition.Changed.Should().Be(c.ExpectedActions.Length != 0);
        transition.Actions.Select(a => a.GetType()).Should().Equal(c.ExpectedActions);
    }

    [Fact]
    public void TheMatrixCoversEveryStateAndEveryInput()
    {
        var cases = MatrixCases();
        cases.Should().HaveCount(7 * 5);
        cases.Select(c => c.From.StateName).Distinct().Should().HaveCount(7);
        cases.Select(c => c.Input.GetType()).Distinct().Should().HaveCount(5);
    }

    // ---- paths ----

    [Fact]
    public void StartSendsTheCommandAndSetsTheDeadline()
    {
        var saga = PaymentAllocationSaga.Start(PaymentId, LoanId, EurOf("100.00"));

        var transition = saga.Handle(new Start(Command), StartAt, Policy);

        saga.State.Should().Be(new AwaitingLoan(Command, 1, StartAt + TimeSpan.FromMinutes(5)));
        transition.Actions.Should().Equal(new SendApplyPaymentCommand(Command, 1));
        saga.Version.Should().Be(0);
    }

    [Fact]
    public void AFullApplicationCompletesAndPublishesPaymentCompleted()
    {
        var saga = NewSaga(Awaiting(1));

        var transition = saga.Handle(new LoanApplied(Command, EurOf("100.00"), EurOf("0.00")), StartAt, Policy);

        saga.State.Should().Be(new Completed(EurOf("100.00"), EurOf("0.00")));
        transition.Actions.Should().Equal(new PublishPaymentCompleted(EurOf("100.00"), EurOf("0.00")));
    }

    [Fact]
    public void AnOverpaymentRefundsTheExcessAndCompletesWhenTheRefundIsIssued()
    {
        var saga = NewSaga(Awaiting(1));

        var applied = saga.Handle(new LoanApplied(Command, EurOf("80.00"), EurOf("20.00")), StartAt, Policy);

        saga.State.Should().Be(new RefundPending(Refund, EurOf("20.00"), EurOf("80.00"), null));
        applied.Actions.Should().Equal(new RequestRefund(Refund, EurOf("20.00")));

        var issued = saga.Handle(new RefundIssued(Refund), StartAt, Policy);

        saga.State.Should().Be(new Completed(EurOf("80.00"), EurOf("20.00")));
        issued.Actions.Should().Equal(new PublishPaymentCompleted(EurOf("80.00"), EurOf("20.00")));
    }

    [Theory]
    [InlineData(RejectionReason.LOAN_CLOSED)]
    [InlineData(RejectionReason.CURRENCY_MISMATCH)]
    [InlineData(RejectionReason.NOT_FOUND)]
    public void ARejectionRefundsTheWholeAmountAndEndsRefunded(RejectionReason reason)
    {
        var saga = NewSaga(Awaiting(1));

        var rejected = saga.Handle(new LoanRejected(Command, reason), StartAt, Policy);

        saga.State.Should().Be(new RefundPending(Refund, EurOf("100.00"), EurOf("0.00"), reason));
        rejected.Actions.Should().Equal(new RequestRefund(Refund, EurOf("100.00")));

        var issued = saga.Handle(new RefundIssued(Refund), StartAt, Policy);

        saga.State.Should().Be(new Refunded(EurOf("100.00"), reason));
        issued.Actions.Should().Equal(new PublishPaymentRefunded(EurOf("100.00"), reason));
    }

    [Fact]
    public void TheRefundIdFollowsFromTheSagaIdSoARepeatedRequestIsTheSameRefund()
    {
        PaymentAllocationSaga.RefundIdOf(SagaId).Should().Be(PaymentAllocationSaga.RefundIdOf(SagaId));
        PaymentAllocationSaga.RefundIdOf(SagaId).Should().NotBe(PaymentAllocationSaga.RefundIdOf(Guid.NewGuid()));
    }

    [Fact]
    public void TheRefundIdIsAJavaNameUuidFromBytes()
    {
        // MD5("refund:0190a1b2-0000-7000-8000-0000000000a1") with version 3 and the IETF variant.
        var refund = PaymentAllocationSaga.RefundIdOf(SagaId);

        refund.Version.Should().Be(3);
        refund.ToString()[19].Should().BeOneOf('8', '9', 'a', 'b');
        var md5 = System.Security.Cryptography.MD5.HashData(
            System.Text.Encoding.UTF8.GetBytes("refund:0190a1b2-0000-7000-8000-0000000000a1"));
        var hex = Convert.ToHexStringLower(md5);
        refund.ToString("N")[..12].Should().Be(hex[..12]);
        refund.ToString("N")[13..16].Should().Be(hex[13..16]);
    }

    // ---- duplicate, late and stale messages ----

    [Fact]
    public void ADuplicateReplyAfterCompletionChangesNothing()
    {
        var saga = NewSaga(Awaiting(1));
        var reply = new LoanApplied(Command, EurOf("100.00"), EurOf("0.00"));
        saga.Handle(reply, StartAt, Policy);
        var done = saga.State;

        var duplicate = saga.Handle(reply, StartAt, Policy);

        duplicate.Should().Be(Transition.Ignored());
        saga.State.Should().BeSameAs(done);
    }

    [Fact]
    public void ADuplicateReplyWhileTheRefundIsPendingChangesNothing()
    {
        var saga = NewSaga(Awaiting(1));
        var reply = new LoanApplied(Command, EurOf("80.00"), EurOf("20.00"));
        saga.Handle(reply, StartAt, Policy);
        var pending = saga.State;

        saga.Handle(reply, StartAt, Policy).Should().Be(Transition.Ignored());
        saga.Handle(new LoanRejected(Command, RejectionReason.LOAN_CLOSED), StartAt, Policy)
            .Should().Be(Transition.Ignored());
        saga.State.Should().BeSameAs(pending);
    }

    [Fact]
    public void ALateReplyAfterTheSagaFailedIsIgnored()
    {
        var saga = NewSaga(Awaiting(4));
        saga.Handle(new TimedOut(), Later, Policy);
        saga.State.Should().BeOfType<Failed>();

        var late = saga.Handle(new LoanApplied(Command, EurOf("100.00"), EurOf("0.00")), Later, Policy);

        late.Should().Be(Transition.Ignored());
        saga.State.Should().BeOfType<Failed>();
    }

    [Fact]
    public void AReplyToAnotherCommandIsIgnored()
    {
        var saga = NewSaga(Awaiting(2));
        var other = Guid.NewGuid();

        saga.Handle(new LoanApplied(other, EurOf("100.00"), EurOf("0.00")), StartAt, Policy)
            .Should().Be(Transition.Ignored());
        saga.Handle(new LoanRejected(other, RejectionReason.NOT_FOUND), StartAt, Policy)
            .Should().Be(Transition.Ignored());
        saga.State.Should().Be(Awaiting(2));
    }

    [Fact]
    public void ARefundIssuedForAnotherRefundIsIgnored()
    {
        var saga = NewSaga(new RefundPending(Refund, EurOf("20.00"), EurOf("80.00"), null));

        saga.Handle(new RefundIssued(Guid.NewGuid()), StartAt, Policy).Should().Be(Transition.Ignored());
        saga.State.Should().BeOfType<RefundPending>();
    }

    [Fact]
    public void AReplyThatDoesNotAddUpToThePaymentFailsTheSagaWithAnAlert()
    {
        var saga = NewSaga(Awaiting(1));

        var transition = saga.Handle(new LoanApplied(Command, EurOf("60.00"), EurOf("20.00")), StartAt, Policy);

        saga.State.Should().BeOfType<Failed>();
        transition.Actions.Should().ContainSingle().Which.Should().BeOfType<RaiseFailureAlert>();
    }

    // ---- timeout and resend ----

    [Fact]
    public void ATimeoutBeforeTheDeadlineIsIgnored()
    {
        var saga = NewSaga(Awaiting(1));

        var early = saga.Handle(new TimedOut(), StartAt + TimeSpan.FromMinutes(4), Policy);

        early.Should().Be(Transition.Ignored());
        saga.State.Should().Be(Awaiting(1));
    }

    [Fact]
    public void EachTimeoutResendsTheSameCommandUntilTheResendsAreUsedUpThenTheSagaFails()
    {
        var saga = NewSaga(Awaiting(1));
        var now = StartAt;

        for (var attempt = 2; attempt <= 4; attempt++)
        {
            now += TimeSpan.FromMinutes(5);
            var resend = saga.Handle(new TimedOut(), now, Policy);
            resend.Actions.Should().Equal(new SendApplyPaymentCommand(Command, attempt));
            saga.State.Should().Be(new AwaitingLoan(Command, attempt, now + TimeSpan.FromMinutes(5)));
        }

        now += TimeSpan.FromMinutes(5);
        var last = saga.Handle(new TimedOut(), now, Policy);

        saga.State.Should().BeOfType<Failed>();
        last.Actions.Should().ContainSingle().Which.Should().BeOfType<RaiseFailureAlert>();
    }

    [Fact]
    public void AReplyAfterAResendStillCompletesTheSaga()
    {
        var saga = NewSaga(Awaiting(1));
        saga.Handle(new TimedOut(), Later, Policy);

        saga.Handle(new LoanApplied(Command, EurOf("100.00"), EurOf("0.00")), Later, Policy);

        saga.State.Should().BeOfType<Completed>();
    }

    [Fact]
    public void WithNoResendsAllowedTheFirstTimeoutFails()
    {
        var saga = NewSaga(Awaiting(1));

        saga.Handle(new TimedOut(), Later, new SagaPolicy(TimeSpan.FromMinutes(5), 0));

        saga.State.Should().BeOfType<Failed>();
    }

    [Fact]
    public void PolicyRejectsNonsense()
    {
        var zero = () => new SagaPolicy(TimeSpan.Zero, 3);
        var negative = () => new SagaPolicy(TimeSpan.FromMinutes(1), -1);
        zero.Should().Throw<ArgumentException>();
        negative.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void EveryStateHasAStoredNameAndAStep()
    {
        var states = new List<SagaState>
        {
            new Received(), Awaiting(1), new Applied(EurOf("1.00"), EurOf("0.00")),
            new RefundPending(Refund, EurOf("1.00"), EurOf("0.00"), RejectionReason.NOT_FOUND),
            new Completed(EurOf("1.00"), EurOf("0.00")), new Refunded(EurOf("1.00"), RejectionReason.NOT_FOUND),
            new Failed("x"),
        };
        states.Select(s => s.StateName).Should().Equal(
            "RECEIVED", "AWAITING_LOAN", "APPLIED", "REFUND_PENDING", "COMPLETED", "REFUNDED", "FAILED");
        states.Select(s => s.Step).Should().NotContainNulls();
    }
}
