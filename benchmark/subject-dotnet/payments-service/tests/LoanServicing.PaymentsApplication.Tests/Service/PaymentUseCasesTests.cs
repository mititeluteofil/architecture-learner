using FluentAssertions;
using LoanServicing.PaymentsApplication.Error;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsDomain.Error;
using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;
using static LoanServicing.PaymentsApplication.Port.Out.IPaymentMessagePublisher;

namespace LoanServicing.PaymentsApplication.Tests.Service;

/// <summary>The three paths of ADR-0023 (applied, overpaid, rejected) and what the duplicate and late messages do.</summary>
public class PaymentUseCasesTests : UseCaseTestBase
{
    // ---- receiving ----

    [Fact]
    public void receiving_stores_the_payment_starts_the_saga_and_sends_the_command()
    {
        IGetPayment.View view = Receive("100.00");

        view.Status.Should().Be(IGetPayment.Status.AWAITING_LOAN);
        Saga saga = Sagas.Only();
        saga.State.Should().Be(new SagaState.AwaitingLoan(0));
        saga.Deadline.Should().Be(Clock.Instant + TimeSpan.FromMinutes(5));
        Payments.Rows.Should().ContainKey(view.Payment.Id);
        ApplyPaymentToLoan command = Publisher.OfType<ApplyPaymentToLoan>()[0];
        command.CommandId.Should().Be(CommandOf(saga));
        command.SagaId.Should().Be(saga.Id);
        command.Amount.Should().Be(EurOf("100.00"));
        command.LoanId.Should().Be(Loan);
    }

    [Fact]
    public void a_missing_received_on_means_today_in_utc()
    {
        IGetPayment.View view = ReceiveUseCase.Execute(new IReceivePayment.Command(Loan, EurOf("5.00"), null));

        view.Payment.ReceivedOn.Should().Be(new DateOnly(2030, 1, 10));
    }

    [Fact]
    public void a_payment_of_zero_is_refused_and_starts_nothing()
    {
        Action act = () => Receive("0.00");
        act.Should().Throw<InvalidPayment>();

        Sagas.Rows.Should().BeEmpty();
        Publisher.Messages.Should().BeEmpty();
    }

    // ---- path 1: applied in full ----

    [Fact]
    public void a_payment_applied_in_full_completes()
    {
        IGetPayment.View view = Receive("100.00");
        Saga saga = Sagas.Only();

        Replies.Handle(Applied(saga, "100.00", "0.00"));

        Sagas.Only().State.Should().Be(new SagaState.Completed());
        Sagas.Only().Deadline.Should().BeNull();
        Get.Execute(view.Payment.Id).Status.Should().Be(IGetPayment.Status.COMPLETED);
        PaymentCompleted completed = Publisher.OfType<PaymentCompleted>()[0];
        completed.Applied.Should().Be(EurOf("100.00"));
        completed.Refunded.Should().Be(EurOf("0.00"));
        Publisher.OfType<RefundRequested>().Should().BeEmpty();
    }

    // ---- path 2: overpayment ----

    [Fact]
    public void an_overpayment_refunds_the_excess_then_completes()
    {
        IGetPayment.View view = Receive("100.00");
        Saga saga = Sagas.Only();

        Replies.Handle(Applied(saga, "80.00", "20.00"));

        Sagas.Only().State.Should().Be(new SagaState.RefundPending(RefundReason.EXCESS, 0));
        Get.Execute(view.Payment.Id).Status.Should().Be(IGetPayment.Status.REFUND_PENDING);
        RefundRequested requested = Publisher.OfType<RefundRequested>()[0];
        requested.Amount.Should().Be(EurOf("20.00"));
        requested.Reason.Should().Be(RefundReason.EXCESS);
        Publisher.OfType<PaymentCompleted>().Should().BeEmpty();

        RefundWorker.Process().Should().Be(1);

        Sagas.Only().State.Should().Be(new SagaState.Completed());
        Gateway.Attempts.Should().ContainSingle().Which.Amount.Should().Be(EurOf("20.00"));
        Refunds.Rows[view.Payment.Id].Status.Should().Be(RefundStatus.SUCCEEDED);
        PaymentCompleted completed = Publisher.OfType<PaymentCompleted>()[0];
        completed.Applied.Should().Be(EurOf("80.00"));
        completed.Refunded.Should().Be(EurOf("20.00"));
        IGetPayment.View done = Get.Execute(view.Payment.Id);
        done.Status.Should().Be(IGetPayment.Status.COMPLETED);
        done.Refunded.Should().Be(EurOf("20.00"));
    }

    // ---- path 3: rejection and compensation ----

    [Fact]
    public void a_rejection_refunds_the_whole_amount_and_ends_refunded()
    {
        IGetPayment.View view = Receive("100.00");
        Saga saga = Sagas.Only();

        Replies.Handle(Rejected(saga, RejectionReason.LOAN_CLOSED));

        Sagas.Only().State.Should().Be(new SagaState.RefundPending(RefundReason.REJECTED, 0));
        Payments.Rows[view.Payment.Id].Rejection.Should().Be(RejectionReason.LOAN_CLOSED);
        Publisher.OfType<RefundRequested>()[0].Amount.Should().Be(EurOf("100.00"));

        RefundWorker.Process();

        Sagas.Only().State.Should().Be(new SagaState.Refunded());
        PaymentRefunded refunded = Publisher.OfType<PaymentRefunded>()[0];
        refunded.Amount.Should().Be(EurOf("100.00"));
        refunded.Reason.Should().Be(RejectionReason.LOAN_CLOSED);
        Publisher.OfType<PaymentCompleted>().Should().BeEmpty();
        IGetPayment.View done = Get.Execute(view.Payment.Id);
        done.Status.Should().Be(IGetPayment.Status.REFUNDED);
        done.Refunded.Should().Be(EurOf("100.00"));
    }

    // ---- duplicates, late and foreign replies ----

    [Fact]
    public void the_same_message_delivered_twice_has_one_effect()
    {
        Receive("100.00");
        Saga saga = Sagas.Only();
        IHandleLoanReply.Applied reply = Applied(saga, "100.00", "0.00");

        Replies.Handle(reply);
        long version = Sagas.Only().Version;
        Replies.Handle(reply);

        Sagas.Only().Version.Should().Be(version);
        Publisher.OfType<PaymentCompleted>().Should().HaveCount(1);
    }

    [Fact]
    public void a_second_reply_under_a_new_message_id_is_ignored_by_saga_state()
    {
        Receive("100.00");
        Saga saga = Sagas.Only();
        Replies.Handle(Applied(saga, "100.00", "0.00"));

        Replies.Handle(Applied(saga, "100.00", "0.00"));
        Replies.Handle(Rejected(saga, RejectionReason.NOT_FOUND));

        Sagas.Only().State.Should().Be(new SagaState.Completed());
        Publisher.OfType<PaymentCompleted>().Should().HaveCount(1);
        Publisher.OfType<RefundRequested>().Should().BeEmpty();
        Publisher.OfType<PaymentRefunded>().Should().BeEmpty();
    }

    [Fact]
    public void a_reply_after_the_saga_failed_does_not_reopen_it()
    {
        Receive("100.00");
        Saga saga = Sagas.Only();
        for (int i = 0; i < 4; i++)
        {
            Clock.Advance(TimeSpan.FromMinutes(6));
            Sweeper.Sweep();
        }

        Sagas.Only().State.Should().Be(new SagaState.Failed(Step.APPLY_TO_LOAN));

        Replies.Handle(Applied(saga, "100.00", "0.00"));

        Sagas.Only().State.Should().Be(new SagaState.Failed(Step.APPLY_TO_LOAN));
        Publisher.OfType<PaymentCompleted>().Should().BeEmpty();
    }

    [Fact]
    public void a_reply_to_a_command_the_saga_never_sent_is_dropped()
    {
        Receive("100.00");
        Saga saga = Sagas.Only();

        Replies.Handle(new IHandleLoanReply.Applied(Guid.NewGuid(), saga.Id.Value, Guid.NewGuid(),
            EurOf("100.00"), EurOf("0.00")));

        Sagas.Only().State.Should().Be(new SagaState.AwaitingLoan(0));
    }

    [Fact]
    public void a_reply_for_an_unknown_saga_is_dropped()
    {
        Replies.Handle(new IHandleLoanReply.Rejected(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            RejectionReason.NOT_FOUND));

        Publisher.Messages.Should().BeEmpty();
    }

    // ---- the sweeper ----

    [Fact]
    public void the_sweeper_leaves_a_saga_alone_before_its_deadline()
    {
        Receive("100.00");
        Clock.Advance(TimeSpan.FromMinutes(4));

        Sweeper.Sweep().Should().Be(0);

        Publisher.OfType<ApplyPaymentToLoan>().Should().HaveCount(1);
    }

    [Fact]
    public void a_timeout_resends_the_same_command_id()
    {
        Receive("100.00");
        Saga saga = Sagas.Only();
        Clock.Advance(TimeSpan.FromMinutes(5));

        Sweeper.Sweep().Should().Be(1);

        Sagas.Only().State.Should().Be(new SagaState.AwaitingLoan(1));
        Sagas.Only().Deadline.Should().Be(Clock.Instant + TimeSpan.FromMinutes(5));
        Publisher.OfType<ApplyPaymentToLoan>().Should().HaveCount(2)
            .And.OnlyContain(m => m.CommandId == CommandOf(saga));
    }

    [Fact]
    public void after_three_resends_the_next_timeout_fails_the_saga_and_alerts()
    {
        IGetPayment.View view = Receive("100.00");
        for (int i = 0; i < 4; i++)
        {
            Clock.Advance(TimeSpan.FromMinutes(5));
            Sweeper.Sweep();
        }

        Publisher.OfType<ApplyPaymentToLoan>().Should().HaveCount(4);
        Sagas.Only().State.Should().Be(new SagaState.Failed(Step.APPLY_TO_LOAN));
        Alerts.FailedAt.Should().Equal(Step.APPLY_TO_LOAN);
        Get.Execute(view.Payment.Id).Status.Should().Be(IGetPayment.Status.FAILED);

        Clock.Advance(TimeSpan.FromHours(1));
        Sweeper.Sweep().Should().Be(0);
    }

    [Fact]
    public void a_reply_that_arrived_means_the_sweeper_has_nothing_to_resend()
    {
        Receive("100.00");
        Replies.Handle(Applied(Sagas.Only(), "100.00", "0.00"));
        Clock.Advance(TimeSpan.FromMinutes(10));

        Sweeper.Sweep().Should().Be(0);
        Publisher.OfType<ApplyPaymentToLoan>().Should().HaveCount(1);
    }

    // ---- refund retries ----

    [Fact]
    public void a_refund_that_fails_is_retried_after_a_delay_and_then_completes()
    {
        Receive("100.00");
        Replies.Handle(Applied(Sagas.Only(), "90.00", "10.00"));
        Gateway.FailuresLeft = 2;

        RefundWorker.Process().Should().Be(1);
        Sagas.Only().State.Should().Be(new SagaState.RefundPending(RefundReason.EXCESS, 1));
        RefundWorker.Process().Should().Be(0); // not due again yet
        Clock.Advance(TimeSpan.FromSeconds(30));
        RefundWorker.Process().Should().Be(1);
        Sagas.Only().State.Should().Be(new SagaState.RefundPending(RefundReason.EXCESS, 2));
        Clock.Advance(TimeSpan.FromSeconds(60));
        RefundWorker.Process().Should().Be(1);

        Sagas.Only().State.Should().Be(new SagaState.Completed());
        Gateway.Attempts.Should().HaveCount(3);
        Alerts.FailedAt.Should().BeEmpty();
    }

    [Fact]
    public void a_refund_that_keeps_failing_ends_failed_with_an_alert()
    {
        IGetPayment.View view = Receive("100.00");
        Replies.Handle(Rejected(Sagas.Only(), RejectionReason.CURRENCY_MISMATCH));
        Gateway.FailuresLeft = int.MaxValue;

        for (int i = 0; i < 4; i++)
        {
            Clock.Advance(TimeSpan.FromMinutes(5));
            RefundWorker.Process();
        }

        Gateway.Attempts.Should().HaveCount(4);
        Sagas.Only().State.Should().Be(new SagaState.Failed(Step.REFUND_FULL));
        Alerts.FailedAt.Should().Equal(Step.REFUND_FULL);
        Refunds.Rows[view.Payment.Id].Status.Should().Be(RefundStatus.FAILED);
        Publisher.OfType<PaymentRefunded>().Should().BeEmpty();
        Clock.Advance(TimeSpan.FromHours(1));
        RefundWorker.Process().Should().Be(0);
    }

    // ---- reading ----

    [Fact]
    public void an_unknown_payment_is_not_found()
    {
        Action act = () => Get.Execute(PaymentId.NewId());
        act.Should().Throw<PaymentNotFound>();
    }

    [Fact]
    public void a_stale_saga_write_is_a_concurrent_modification()
    {
        Receive("100.00");
        Saga stale = Sagas.Only();
        Replies.Handle(Applied(stale, "100.00", "0.00"));

        Action act = () => Sagas.Update(stale.MoveTo(new SagaState.Failed(Step.APPLY_TO_LOAN), null));

        act.Should().Throw<ConcurrentModification>();
        new SagaId(stale.Id.Value).Should().Be(stale.Id);
    }
}
