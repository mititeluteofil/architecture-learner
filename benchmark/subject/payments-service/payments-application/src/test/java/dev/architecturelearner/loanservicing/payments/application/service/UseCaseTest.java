package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanEvent;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.in.ProcessRefunds;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.SweepSagas;
import dev.architecturelearner.loanservicing.payments.application.testing.Fakes;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.model.Saga;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.Step;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

/** Wires every service by hand against the in-memory adapters. */
abstract class UseCaseTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final LoanId LOAN = new LoanId(UUID.randomUUID());

    final Fakes.MutableClock clock = new Fakes.MutableClock();
    final Fakes.InMemoryPayments payments = new Fakes.InMemoryPayments();
    final Fakes.InMemorySagas sagas = new Fakes.InMemorySagas();
    final Fakes.InMemoryRefunds refunds = new Fakes.InMemoryRefunds();
    final Fakes.RecordingPublisher publisher = new Fakes.RecordingPublisher();
    final Fakes.InMemoryInbox inbox = new Fakes.InMemoryInbox();
    final Fakes.InMemoryLoanViews loanViews = new Fakes.InMemoryLoanViews();
    final Fakes.RecordingAlerts alerts = new Fakes.RecordingAlerts();
    final Fakes.ScriptedRefundGateway gateway = new Fakes.ScriptedRefundGateway();

    final PaymentsServices services = new PaymentsServices(sagas, payments, refunds, loanViews, publisher, alerts,
            clock);
    final ReceivePayment receive = services.receivePayment();
    final GetPayment get = services.getPayment();
    final HandleLoanReply replies = services.handleLoanReply(inbox);
    final HandleLoanEvent loanEvents = services.handleLoanEvent(inbox);
    final SweepSagas sweeper = services.sweepSagas(new Fakes.DirectUnitOfWork());
    final ProcessRefunds refundWorker = services.processRefunds(gateway, new Fakes.DirectUnitOfWork());

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    GetPayment.View receive(String amount) {
        return receive.execute(new ReceivePayment.Command(LOAN, eur(amount), LocalDate.of(2030, 1, 10)));
    }

    UUID commandOf(Saga saga) {
        return PaymentAllocationSaga.commandId(saga.id(), Step.APPLY_TO_LOAN);
    }

    HandleLoanReply.Applied applied(Saga saga, String applied, String excess) {
        return new HandleLoanReply.Applied(UUID.randomUUID(), saga.id().value(), commandOf(saga), eur(applied),
                eur(excess));
    }

    HandleLoanReply.Rejected rejected(Saga saga, RejectionReason reason) {
        return new HandleLoanReply.Rejected(UUID.randomUUID(), saga.id().value(), commandOf(saga), reason);
    }
}
