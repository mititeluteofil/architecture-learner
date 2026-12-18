package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.application.testing.FakeRefundGateway;
import dev.architecturelearner.loanservicing.payments.application.testing.InMemoryInbox;
import dev.architecturelearner.loanservicing.payments.application.testing.InMemoryLoanViews;
import dev.architecturelearner.loanservicing.payments.application.testing.InMemoryPaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.testing.InMemoryRefundRequests;
import dev.architecturelearner.loanservicing.payments.application.testing.InMemorySagaRepository;
import dev.architecturelearner.loanservicing.payments.application.testing.MutableClock;
import dev.architecturelearner.loanservicing.payments.application.testing.RecordingPaymentMessages;
import dev.architecturelearner.loanservicing.payments.application.testing.RecordingSagaAlerts;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaPolicy;

import java.math.BigDecimal;
import java.time.Duration;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

/** All fakes and all services of the context, wired as bootstrap wires them (minus the transactions). */
final class Fixtures {

    static final Currency EUR = Currency.getInstance("EUR");
    static final SagaPolicy POLICY = new SagaPolicy(Duration.ofMinutes(5), 3);

    final MutableClock clock = MutableClock.at("2026-03-01T10:00:00Z");
    final InMemoryPaymentRepository payments = new InMemoryPaymentRepository();
    final InMemorySagaRepository sagas = new InMemorySagaRepository();
    final RecordingPaymentMessages messages = new RecordingPaymentMessages();
    final InMemoryRefundRequests refunds = new InMemoryRefundRequests();
    final FakeRefundGateway gateway = new FakeRefundGateway();
    final InMemoryInbox inbox = new InMemoryInbox();
    final InMemoryLoanViews views = new InMemoryLoanViews();
    final RecordingSagaAlerts alerts = new RecordingSagaAlerts();

    final ReceivePaymentService receive = new ReceivePaymentService(payments, sagas, messages, refunds, alerts, clock,
            POLICY);
    final GetPaymentService get = new GetPaymentService(payments, sagas);
    final HandleLoanReplyService replies = new HandleLoanReplyService(inbox, payments, sagas, messages, refunds,
            alerts, clock, POLICY);
    final SweepTimedOutSagasService sweeper = new SweepTimedOutSagasService(payments, sagas, messages, refunds, alerts,
            clock, POLICY);
    final IssueRequestedRefundsService refundWorker = new IssueRequestedRefundsService(refunds, gateway, payments,
            sagas, messages, alerts, clock, POLICY);

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    GetPayment.PaymentView receive(String amount) {
        return receive.handle(new ReceivePayment.Command(UUID.randomUUID(), eur(amount), LocalDate.parse("2026-03-01")));
    }
}
