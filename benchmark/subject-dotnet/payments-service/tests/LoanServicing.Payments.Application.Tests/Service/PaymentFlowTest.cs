using FluentAssertions;
using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Application.Tests.Fixture;
using LoanServicing.Payments.Application.View;
using LoanServicing.Payments.Domain.Error;
using LoanServicing.Payments.Domain.Event;
using LoanServicing.Payments.Domain.Model;
using LoanServicing.Payments.Domain.Saga;
using static LoanServicing.Payments.Application.Tests.Fixture.World;

namespace LoanServicing.Payments.Application.Tests.Service;

/// <summary>The use cases against in-memory fakes: the three saga paths, idempotency, timeouts and the refund step.</summary>
public class PaymentFlowTest
{
    private readonly World _world = new();
    private readonly LoanId _loan = new(Guid.NewGuid());

    private PaymentView Receive(string amount, string key) =>
        _world.Receive.Receive(new IReceivePayment.Command(_loan, EurOf(amount), new DateOnly(2030, 1, 15), key));

    private static IHandleLoanReply.Applied Applied(PaymentView view, string applied, string excess) =>
        new(view.Saga.Id, view.Saga.CommandId, EurOf(applied), EurOf(excess));

    private SagaState StateOf(PaymentView view) =>
        _world.Get.Get(new IGetPayment.Query(view.Payment.Id)).Saga.State;

    // ---- receiving -------------------------------------------------------------------------------------------

    [Fact]
    public void ReceivingAPaymentStoresItAndSendsTheCommandOnce()
    {
        var view = Receive("150.00", "key-1");

        view.Saga.State.Should().Be(new SagaState.AwaitingLoan());
        view.Saga.Deadline.Should().Be(_world.Clock.GetUtcNow() + Policy.Timeout);
        var command = _world.Commands.Should().ContainSingle().Subject;
        command.SagaId.Should().Be(view.Saga.Id);
        command.CommandId.Should().Be(view.Saga.CommandId);
        command.PaymentId.Should().Be(view.Payment.Id);
        command.LoanId.Should().Be(_loan);
        command.Amount.Should().Be(EurOf("150"));
        command.ReceivedOn.Should().Be(new DateOnly(2030, 1, 15));
    }

    [Fact]
    public void ReplayingTheSameKeyReturnsTheSamePaymentWithoutANewCommand()
    {
        var first = Receive("150.00", "key-1");
        var second = Receive("150.00", "key-1");

        second.Payment.Should().Be(first.Payment);
        second.Saga.Id.Should().Be(first.Saga.Id);
        _world.Commands.Should().HaveCount(1);
        _world.Store.Payments.Should().HaveCount(1);
    }

    [Fact]
    public void TheSameKeyWithAnotherAmountIsAConflict()
    {
        Receive("150.00", "key-1");

        var act = () => Receive("151.00", "key-1");

        act.Should().Throw<IdempotencyConflict>();
        _world.Commands.Should().HaveCount(1);
    }

    [Fact]
    public void APaymentThatIsNotPositiveOrHasNoKeyIsRejected()
    {
        ((Action)(() => Receive("0", "key-1"))).Should().Throw<InvalidPayment>();
        ((Action)(() => Receive("-5", "key-2"))).Should().Throw<InvalidPayment>();
        ((Action)(() => Receive("5", " "))).Should().Throw<InvalidPayment>();
        _world.Store.Payments.Should().BeEmpty();
        _world.Commands.Should().BeEmpty();
    }

    [Fact]
    public void AnUnknownPaymentIsNotFound()
    {
        var act = () => _world.Get.Get(new IGetPayment.Query(PaymentId.NewId()));

        act.Should().Throw<PaymentNotFound>();
    }

    // ---- the three paths -------------------------------------------------------------------------------------

    [Fact]
    public void AnExactPaymentIsAppliedAndCompleted()
    {
        var view = Receive("150", "key-1");

        _world.Replies.Handle(Applied(view, "150", "0"));

        StateOf(view).Should().Be(new SagaState.Completed());
        _world.Store.Refunds.Should().BeEmpty();
        var completed = _world.Events.Should().ContainSingle().Subject.Should().BeOfType<PaymentCompleted>().Subject;
        completed.Applied.Should().Be(EurOf("150"));
        completed.Refunded.Should().Be(Money.Zero(Eur));
    }

    [Fact]
    public void AnOverpaymentRefundsTheExcessAndThenCompletes()
    {
        var view = Receive("150", "key-1");

        _world.Replies.Handle(Applied(view, "100", "50"));

        StateOf(view).Should().Be(new SagaState.RefundPending(RefundCause.EXCESS));
        var refund = _world.Store.Refunds.Values.Should().ContainSingle().Subject;
        refund.Amount.Should().Be(EurOf("50"));
        refund.Status.Should().Be(RefundStatus.PENDING);
        _world.Events.Should().BeEmpty("nothing is announced before the money went back");

        _world.RefundWorker.IssuePending().Should().Be(1);

        StateOf(view).Should().Be(new SagaState.Completed());
        _world.IssuedRefunds.Should().ContainSingle().Which.Amount.Should().Be(EurOf("50"));
        _world.Events.Should().HaveCount(2);
        _world.Events[0].Should().BeOfType<RefundIssued>();
        _world.Events[1].Should().BeOfType<PaymentCompleted>().Which.Refunded.Should().Be(EurOf("50"));
        _world.RefundWorker.IssuePending().Should().Be(0, "nothing left to do");
    }

    [Fact]
    public void ARejectionRefundsTheWholePaymentAndEndsRefunded()
    {
        var view = Receive("150", "key-1");

        _world.Replies.Handle(new IHandleLoanReply.Rejected(view.Saga.Id, view.Saga.CommandId, RejectionReason.LOAN_CLOSED));
        StateOf(view).Should().Be(new SagaState.RefundPending(RefundCause.REJECTED));
        _world.RefundWorker.IssuePending();

        StateOf(view).Should().Be(new SagaState.Refunded());
        _world.IssuedRefunds.Should().ContainSingle().Which.Amount.Should().Be(EurOf("150"));
        var refunded = _world.Events[1].Should().BeOfType<PaymentRefunded>().Subject;
        refunded.Refunded.Should().Be(EurOf("150"));
        refunded.Reason.Should().Be(RejectionReason.LOAN_CLOSED);
    }

    // ---- duplicates, unknown sagas ---------------------------------------------------------------------------

    [Fact]
    public void ADuplicateReplyDoesNotRefundTwice()
    {
        var view = Receive("150", "key-1");

        _world.Replies.Handle(Applied(view, "100", "50"));
        _world.Replies.Handle(Applied(view, "100", "50"));
        _world.RefundWorker.IssuePending();
        _world.Replies.Handle(Applied(view, "100", "50"));

        _world.Store.Refunds.Should().HaveCount(1);
        _world.IssuedRefunds.Should().HaveCount(1);
        _world.Events.OfType<PaymentCompleted>().Should().HaveCount(1);
    }

    [Fact]
    public void AReplyForAnUnknownSagaIsIgnored()
    {
        _world.Replies.Handle(new IHandleLoanReply.Applied(SagaId.NewId(), CommandId.NewId(), EurOf("1"), EurOf("0")));

        _world.Events.Should().BeEmpty();
        _world.Store.Sagas.Should().BeEmpty();
    }

    // ---- timeouts --------------------------------------------------------------------------------------------

    [Fact]
    public void TheSweeperLeavesASagaAloneUntilItsDeadline()
    {
        Receive("150", "key-1");
        _world.Clock.Advance(TimeSpan.FromMinutes(4));

        _world.Sweeper.Sweep().Should().Be(0);
        _world.Commands.Should().HaveCount(1);
    }

    [Fact]
    public void TheSweeperResendsTheSameCommandThenFailsAndRaisesTheAlert()
    {
        var view = Receive("150", "key-1");

        for (var resend = 1; resend <= 3; resend++)
        {
            _world.Clock.Advance(Policy.Timeout);
            _world.Sweeper.Sweep().Should().Be(1);
            _world.Commands.Should().HaveCount(1 + resend);
        }

        _world.Commands.Should().OnlyContain(c => c.CommandId == view.Saga.CommandId);
        _world.Alerts.Should().BeEmpty();

        _world.Clock.Advance(Policy.Timeout);
        _world.Sweeper.Sweep().Should().Be(1);

        StateOf(view).Should().Be(new SagaState.Failed());
        _world.Alerts.Should().ContainSingle().Which.Should().Contain(view.Saga.Id.ToString());
        _world.Events.Should().ContainSingle().Which.Should().BeOfType<PaymentFailed>();
        _world.Clock.Advance(TimeSpan.FromDays(1));
        _world.Sweeper.Sweep().Should().Be(0, "a failed saga is not swept again");
    }

    [Fact]
    public void AReplyAfterTheSagaFailedIsHonouredSoNoMoneyIsStuck()
    {
        var view = Receive("150", "key-1");
        for (var i = 0; i <= 3; i++)
        {
            _world.Clock.Advance(Policy.Timeout);
            _world.Sweeper.Sweep();
        }

        StateOf(view).Should().Be(new SagaState.Failed());

        _world.Replies.Handle(Applied(view, "100", "50"));
        _world.RefundWorker.IssuePending();

        StateOf(view).Should().Be(new SagaState.Completed());
        _world.IssuedRefunds.Should().HaveCount(1);
    }

    [Fact]
    public void AReplyArrivingBeforeTheSweeperMeansNoResend()
    {
        var view = Receive("150", "key-1");
        _world.Replies.Handle(Applied(view, "150", "0"));
        _world.Clock.Advance(TimeSpan.FromHours(1));

        _world.Sweeper.Sweep().Should().Be(0);
        _world.Commands.Should().HaveCount(1);
    }

    // ---- the refund step -------------------------------------------------------------------------------------

    [Fact]
    public void AFailingRefundStaysPendingIsRetriedWithTheSameIdAndIssuesOnce()
    {
        var view = Receive("150", "key-1");
        _world.Replies.Handle(Applied(view, "100", "50"));
        _world.GatewayFailures = 1;

        _world.RefundWorker.IssuePending().Should().Be(0);

        var refund = _world.Store.Refunds.Values.Should().ContainSingle().Subject;
        refund.Status.Should().Be(RefundStatus.PENDING);
        refund.Attempts.Should().Be(1);
        refund.LastError.Should().Contain("gateway is down");
        StateOf(view).Should().Be(new SagaState.RefundPending(RefundCause.EXCESS));

        _world.RefundWorker.IssuePending().Should().Be(1);

        _world.IssuedRefunds.Should().HaveCount(1);
        _world.IssuedRefunds[0].Id.Should().Be(Refund.IdFor(view.Saga.Id));
        StateOf(view).Should().Be(new SagaState.Completed());
    }
}
