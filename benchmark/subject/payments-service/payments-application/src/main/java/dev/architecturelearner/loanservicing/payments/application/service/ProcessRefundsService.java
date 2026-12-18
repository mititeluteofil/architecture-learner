package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.ProcessRefunds;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundGateway;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.UnitOfWork;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.model.Saga;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.RefundPending;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

import java.time.Clock;
import java.util.List;

/**
 * The refund step of the saga. The gateway is called under the saga's row lock, so two replicas never refund one
 * payment twice; the refund id is the gateway's idempotency key anyway. A refund that throws is a failed refund.
 */
public final class ProcessRefundsService implements ProcessRefunds {

    private static final Logger LOG = LoggerFactory.getLogger(ProcessRefundsService.class);

    private final SagaRepository sagas;
    private final PaymentRepository payments;
    private final RefundRepository refunds;
    private final RefundGateway gateway;
    private final SagaEngine engine;
    private final UnitOfWork unitOfWork;
    private final Clock clock;

    ProcessRefundsService(SagaRepository sagas, PaymentRepository payments, RefundRepository refunds,
                          RefundGateway gateway, SagaEngine engine, UnitOfWork unitOfWork, Clock clock) {
        this.sagas = sagas;
        this.payments = payments;
        this.refunds = refunds;
        this.gateway = gateway;
        this.engine = engine;
        this.unitOfWork = unitOfWork;
        this.clock = clock;
    }

    @Override
    public int process() {
        List<SagaId> due = unitOfWork.inTransaction(
                () -> sagas.findDueRefunds(clock.instant(), SweepSagasService.BATCH));
        int attempted = 0;
        for (SagaId id : due) {
            try {
                if (unitOfWork.inTransaction(() -> refund(id))) {
                    attempted++;
                }
            } catch (RuntimeException e) {
                LOG.warn("Refund for saga {} could not be recorded; it is retried on the next run", id, e);
            }
        }
        return attempted;
    }

    private boolean refund(SagaId id) {
        Saga saga = sagas.lockById(id).orElse(null);
        if (saga == null || !(saga.state() instanceof RefundPending pending) || !saga.isDue(clock.instant())) {
            return false;
        }
        var payment = payments.findById(saga.paymentId()).orElseThrow(
                () -> new IllegalStateException("Saga " + id + " has no payment " + saga.paymentId()));
        Refund refund = refunds.findByPayment(saga.paymentId()).orElseThrow(
                () -> new IllegalStateException("Saga " + id + " is owed a refund that does not exist"));
        boolean succeeded;
        try {
            gateway.refund(refund);
            succeeded = true;
        } catch (RuntimeException e) {
            LOG.warn("Refund {} of payment {} failed (attempt {})", refund.id(), refund.paymentId(),
                    refund.attempts() + 1, e);
            succeeded = false;
        }
        boolean finalAttempt = pending.failures() >= PaymentAllocationSaga.MAX_REFUND_RETRIES;
        refunds.save(succeeded ? refund.succeeded() : refund.failed(finalAttempt));
        engine.run(saga, payment, succeeded ? new SagaInput.RefundSucceeded() : new SagaInput.RefundFailed());
        return true;
    }
}
