using FluentAssertions;
using LoanServicing.PaymentsService.Application.Error;
using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Application.Service;
using LoanServicing.PaymentsService.Domain.Error;
using LoanServicing.PaymentsService.Domain.Model;
using LoanServicing.PaymentsService.Domain.Saga;
using static LoanServicing.PaymentsService.Application.Tests.Service.Fixtures;

namespace LoanServicing.PaymentsService.Application.Tests.Service;

public class PaymentServicesTest
{
    private readonly Fixtures _f = new();

    private IHandleLoanReply.Reply.Applied Applied(IGetPayment.PaymentView view, string applied, string excess)
    {
        var command = _f.Messages.Commands[^1];
        return new IHandleLoanReply.Reply.Applied(
            command.CommandId, command.SagaId, view.PaymentId, EurOf(applied), EurOf(excess));
    }

    private IHandleLoanReply.Reply.Rejected Rejected(IGetPayment.PaymentView view, RejectionReason reason)
    {
        var command = _f.Messages.Commands[^1];
        return new IHandleLoanReply.Reply.Rejected(command.CommandId, command.SagaId, view.PaymentId, reason);
    }

    private SagaState StateOf(IGetPayment.PaymentView view) => _f.Get.Handle(new IGetPayment.Query(view.PaymentId)).State;

    // ---- ReceivePayment ----

    [Fact]
    public void ReceivingAPaymentStoresItStartsTheSagaAndWritesTheCommand()
    {
        var view = _f.Receive("100.00");

        view.State.Should().BeOfType<SagaState.AwaitingLoan>();
        _f.Payments.Size.Should().Be(1);
        _f.Messages.Commands.Should().HaveCount(1);
        var command = _f.Messages.Commands[0];
        command.Payment.Amount.Should().Be(EurOf("100.00"));
        command.SagaId.Should().Be(_f.Sagas.All()[0].Id);
        ((SagaState.AwaitingLoan)view.State).CommandId.Should().Be(command.CommandId);
    }

    [Fact]
    public void GetPaymentShowsTheSagaState()
    {
        var view = _f.Receive("100.00");

        StateOf(view).Should().Be(view.State);
        var unknown = () => _f.Get.Handle(new IGetPayment.Query(Guid.NewGuid()));
        unknown.Should().Throw<PaymentNotFound>();
    }

    // ---- HandleLoanReply ----

    [Fact]
    public void AFullApplicationCompletesThePaymentAndPublishesAnEvent()
    {
        var view = _f.Receive("100.00");

        _f.Replies.Handle(Guid.NewGuid(), Applied(view, "100.00", "0.00"));

        StateOf(view).Should().BeOfType<SagaState.Completed>();
        _f.Messages.Events.Should().Equal("completed:100.00 EUR:0.00 EUR");
        _f.Refunds.Pending().Should().BeEmpty();
    }

    [Fact]
    public void AnOverpaymentRequestsARefundOfTheExcess()
    {
        var view = _f.Receive("100.00");

        _f.Replies.Handle(Guid.NewGuid(), Applied(view, "80.00", "20.00"));

        StateOf(view).Should().BeOfType<SagaState.RefundPending>();
        _f.Refunds.Pending().Should().ContainSingle().Which.Amount.Should().Be(EurOf("20.00"));
        _f.Messages.Events.Should().BeEmpty();
    }

    [Fact]
    public void ARejectionRequestsARefundOfTheWholeAmount()
    {
        var view = _f.Receive("100.00");

        _f.Replies.Handle(Guid.NewGuid(), Rejected(view, RejectionReason.LOAN_CLOSED));

        _f.Refunds.Pending().Should().ContainSingle().Which.Amount.Should().Be(EurOf("100.00"));
    }

    [Fact]
    public void ARedeliveredReplyIsANoOp()
    {
        var view = _f.Receive("100.00");
        var messageId = Guid.NewGuid();
        var reply = Applied(view, "80.00", "20.00");

        _f.Replies.Handle(messageId, reply);
        var version = _f.Sagas.All()[0].Version;
        _f.Replies.Handle(messageId, reply);

        _f.Sagas.All()[0].Version.Should().Be(version);
        _f.Refunds.Pending().Should().HaveCount(1);
    }

    [Fact]
    public void ASecondCopyOfTheReplyWithAnotherEnvelopeIdIsIgnoredBySaga()
    {
        var view = _f.Receive("100.00");
        var reply = Applied(view, "100.00", "0.00");

        _f.Replies.Handle(Guid.NewGuid(), reply);
        _f.Replies.Handle(Guid.NewGuid(), reply);

        _f.Messages.Events.Should().HaveCount(1);
    }

    [Fact]
    public void AReplyForAnUnknownSagaIsDroppedButRemembered()
    {
        var messageId = Guid.NewGuid();

        _f.Replies.Handle(
            messageId,
            new IHandleLoanReply.Reply.Rejected(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), RejectionReason.NOT_FOUND));

        _f.Inbox.Size.Should().Be(1);
        _f.Refunds.Pending().Should().BeEmpty();
    }

    // ---- sweeper ----

    [Fact]
    public void TheSweeperResendsTheSameCommandWhenTheReplyIsLate()
    {
        var view = _f.Receive("100.00");
        var commandId = _f.Messages.Commands[0].CommandId;

        _f.Sweeper.Sweep().Should().Be(0);
        _f.Clock.Advance(TimeSpan.FromMinutes(6));
        _f.Sweeper.Sweep().Should().Be(1);

        _f.Messages.Commands.Should().HaveCount(2);
        _f.Messages.Commands[1].CommandId.Should().Be(commandId);
        ((SagaState.AwaitingLoan)StateOf(view)).Attempts.Should().Be(2);
    }

    [Fact]
    public void AfterTheThirdResendTheSagaFailsAndAnAlertIsRaised()
    {
        var view = _f.Receive("100.00");

        for (var i = 0; i < 4; i++)
        {
            _f.Clock.Advance(TimeSpan.FromMinutes(6));
            _f.Sweeper.Sweep();
        }

        _f.Messages.Commands.Should().HaveCount(4);
        StateOf(view).Should().BeOfType<SagaState.Failed>();
        _f.Alerts.Causes.Should().HaveCount(1);
        _f.Clock.Advance(TimeSpan.FromMinutes(6));
        _f.Sweeper.Sweep().Should().Be(0);
    }

    [Fact]
    public void AReplyAfterAResendCompletesThePaymentOnce()
    {
        var view = _f.Receive("100.00");
        _f.Clock.Advance(TimeSpan.FromMinutes(6));
        _f.Sweeper.Sweep();

        _f.Replies.Handle(Guid.NewGuid(), Applied(view, "100.00", "0.00"));
        _f.Replies.Handle(Guid.NewGuid(), Applied(view, "100.00", "0.00"));

        _f.Messages.Events.Should().Equal("completed:100.00 EUR:0.00 EUR");
    }

    // ---- refund worker ----

    [Fact]
    public void TheRefundWorkerIssuesTheExcessRefundAndCompletesTheSaga()
    {
        var view = _f.Receive("100.00");
        _f.Replies.Handle(Guid.NewGuid(), Applied(view, "80.00", "20.00"));

        _f.RefundWorker.Issue().Should().Be(1);

        _f.Gateway.Issued.Should().HaveCount(1);
        _f.Refunds.Pending().Should().BeEmpty();
        StateOf(view).Should().BeOfType<SagaState.Completed>();
        _f.Messages.Events.Should().Equal("refundIssued:20.00 EUR", "completed:80.00 EUR:20.00 EUR");
        _f.RefundWorker.Issue().Should().Be(0);
    }

    [Fact]
    public void ARejectedPaymentEndsRefundedWithAnEvent()
    {
        var view = _f.Receive("100.00");
        _f.Replies.Handle(Guid.NewGuid(), Rejected(view, RejectionReason.NOT_FOUND));

        _f.RefundWorker.Issue();

        StateOf(view).Should().BeOfType<SagaState.Refunded>();
        _f.Messages.Events.Should().Equal("refundIssued:100.00 EUR", "refunded:100.00 EUR:NOT_FOUND");
    }

    [Fact]
    public void AFailingGatewayLeavesTheRefundForTheNextRun()
    {
        var view = _f.Receive("100.00");
        _f.Replies.Handle(Guid.NewGuid(), Rejected(view, RejectionReason.LOAN_CLOSED));
        _f.Gateway.Failure = new InvalidOperationException("gateway down");

        _f.RefundWorker.Issue().Should().Be(0);

        _f.Refunds.Pending().Should().ContainSingle().Which.Attempts.Should().Be(1);
        StateOf(view).Should().BeOfType<SagaState.RefundPending>();
        _f.Messages.Events.Should().BeEmpty();

        _f.Gateway.Failure = null;
        _f.RefundWorker.Issue().Should().Be(1);
        StateOf(view).Should().BeOfType<SagaState.Refunded>();
    }

    // ---- TrackLoan and the saga repository fake ----

    [Fact]
    public void TrackLoanKeepsTheCurrencyWhenALaterEventHasNone()
    {
        var track = new TrackLoanService(_f.Inbox, _f.Views);
        var loan = Guid.NewGuid();

        track.Handle(Guid.NewGuid(), new ITrackLoan.LoanChange(loan, "DRAFT", Eur));
        track.Handle(Guid.NewGuid(), new ITrackLoan.LoanChange(loan, "ACTIVE", null));

        var view = _f.Views.Find(loan);
        view.Should().NotBeNull();
        view!.State.Should().Be("ACTIVE");
        view.Currency.Should().Be(Eur);
    }

    [Fact]
    public void TrackLoanIgnoresARedeliveredEvent()
    {
        var track = new TrackLoanService(_f.Inbox, _f.Views);
        var loan = Guid.NewGuid();
        var messageId = Guid.NewGuid();

        track.Handle(messageId, new ITrackLoan.LoanChange(loan, "ACTIVE", Eur));
        track.Handle(messageId, new ITrackLoan.LoanChange(loan, "CLOSED", null));

        _f.Views.Find(loan)!.State.Should().Be("ACTIVE");
    }

    [Fact]
    public void SavingASagaThatWasChangedMeanwhileIsAConflict()
    {
        _f.Receive("100.00");
        var one = _f.Sagas.All()[0];
        var two = _f.Sagas.FindById(one.Id)!;
        _f.Sagas.Save(one);

        var save = () => _f.Sagas.Save(two);
        save.Should().Throw<ConcurrentModification>();
    }
}
