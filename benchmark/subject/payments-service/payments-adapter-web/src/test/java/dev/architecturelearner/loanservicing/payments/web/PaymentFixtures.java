package dev.architecturelearner.loanservicing.payments.web;

import dev.architecturelearner.loanservicing.payments.application.view.PaymentView;
import dev.architecturelearner.loanservicing.payments.domain.model.CommandId;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundCause;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundStatus;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;

import java.math.BigDecimal;
import java.time.Instant;
import java.time.LocalDate;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

/** Fixed ids and views shared by the controller tests and the contract base class. */
final class PaymentFixtures {

    static final UUID LOAN = UUID.fromString("0192f3a0-0000-7000-8000-000000000001");
    static final UUID PAYMENT = UUID.fromString("33333333-3333-4333-8333-333333333333");
    static final UUID REFUND = UUID.fromString("44444444-4444-4444-8444-444444444444");
    static final Currency EUR = Currency.getInstance("EUR");
    static final Instant NOW = Instant.parse("2030-01-15T10:00:00Z");

    private PaymentFixtures() {
    }

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    static Payment payment() {
        return new Payment(new PaymentId(PAYMENT), new LoanId(LOAN), eur("150.00"), LocalDate.parse("2030-01-15"),
            "pay-key-1", "hash", NOW);
    }

    /** Just received: the command is out and the saga waits for loan-service. */
    static PaymentView awaitingLoan() {
        Payment payment = payment();
        PaymentAllocationSaga saga = PaymentAllocationSaga.begin(payment.id(), payment.loanId(), payment.amount())
            .handle(new SagaInput.Start(NOW)).saga();
        return new PaymentView(payment, saga, List.of());
    }

    /** Overpaid by 50: the loan took 100 and the excess was refunded. */
    static PaymentView completedWithRefund() {
        Payment payment = payment();
        PaymentAllocationSaga begun = PaymentAllocationSaga.begin(payment.id(), payment.loanId(), payment.amount());
        CommandId command = begun.commandId();
        PaymentAllocationSaga saga = begun.handle(new SagaInput.Start(NOW)).saga()
            .handle(new SagaInput.LoanApplied(command, eur("100"), eur("50"))).saga()
            .handle(new SagaInput.RefundDone()).saga();
        Refund refund = new Refund(new RefundId(REFUND), payment.id(), new SagaId(UUID.randomUUID()), eur("50"),
            RefundCause.EXCESS, RefundStatus.ISSUED, 1, null, NOW, NOW);
        return new PaymentView(payment, saga, List.of(refund));
    }
}
