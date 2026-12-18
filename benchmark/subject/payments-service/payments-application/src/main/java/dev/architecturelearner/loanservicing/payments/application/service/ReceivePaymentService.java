package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.domain.error.IdempotencyConflict;
import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaPolicy;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.UnitOfWork;
import dev.architecturelearner.loanservicing.payments.application.view.PaymentView;

import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.time.Clock;
import java.util.HexFormat;
import java.util.List;

/** Stores the payment, creates its saga and sends the command: one transaction, so nothing is half received. */
public final class ReceivePaymentService implements ReceivePayment {

    private final PaymentRepository payments;
    private final SagaRepository sagas;
    private final RefundRepository refunds;
    private final SagaCoordinator coordinator;
    private final UnitOfWork unitOfWork;
    private final Clock clock;

    public ReceivePaymentService(PaymentRepository payments, SagaRepository sagas, RefundRepository refunds,
                                 SagaMessages messages, SagaAlerts alerts, UnitOfWork unitOfWork, Clock clock,
                                 SagaPolicy policy) {
        this.payments = payments;
        this.sagas = sagas;
        this.refunds = refunds;
        this.coordinator = new SagaCoordinator(sagas, payments, refunds, messages, alerts, clock, policy);
        this.unitOfWork = unitOfWork;
        this.clock = clock;
    }

    @Override
    public PaymentView receive(Command command) {
        if (command.idempotencyKey() == null || command.idempotencyKey().isBlank()) {
            throw new InvalidPayment("An idempotency key is required");
        }
        if (!command.amount().isPositive()) {
            throw new InvalidPayment("The amount must be positive, got " + command.amount().amount().toPlainString());
        }
        String hash = hash(command);
        return unitOfWork.inTransaction(() -> {
            var existing = payments.findByIdempotencyKey(command.idempotencyKey());
            if (existing.isPresent()) {
                if (!existing.get().requestHash().equals(hash)) {
                    throw new IdempotencyConflict(command.idempotencyKey());
                }
                return view(existing.get());
            }
            Payment payment = new Payment(PaymentId.newId(), command.loanId(), command.amount(), command.receivedOn(),
                command.idempotencyKey(), hash, clock.instant());
            payments.insert(payment);
            PaymentAllocationSaga saga = PaymentAllocationSaga.begin(payment.id(), payment.loanId(), payment.amount());
            sagas.insert(saga);
            saga = coordinator.apply(saga, new SagaInput.Start(coordinator.now()));
            return new PaymentView(payment, saga, List.of());
        });
    }

    private PaymentView view(Payment payment) {
        return new PaymentView(payment, sagas.findByPaymentId(payment.id()).orElseThrow(),
            refunds.findForPayment(payment.id()));
    }

    private static String hash(Command command) {
        String text = command.loanId() + "|" + command.amount().amount().toPlainString() + "|"
            + command.amount().currency().getCurrencyCode() + "|" + command.receivedOn();
        try {
            return HexFormat.of().formatHex(
                MessageDigest.getInstance("SHA-256").digest(text.getBytes(StandardCharsets.UTF_8)));
        } catch (NoSuchAlgorithmException e) {
            throw new IllegalStateException(e);
        }
    }
}
