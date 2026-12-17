package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.SweepSagas;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.UnitOfWork;
import dev.architecturelearner.loanservicing.payments.domain.model.Saga;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.AwaitingLoan;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

import java.time.Clock;
import java.util.List;

public final class SweepSagasService implements SweepSagas {

    static final int BATCH = 50;

    private static final Logger LOG = LoggerFactory.getLogger(SweepSagasService.class);

    private final SagaRepository sagas;
    private final PaymentRepository payments;
    private final SagaEngine engine;
    private final UnitOfWork unitOfWork;
    private final Clock clock;

    SweepSagasService(SagaRepository sagas, PaymentRepository payments, SagaEngine engine, UnitOfWork unitOfWork,
                      Clock clock) {
        this.sagas = sagas;
        this.payments = payments;
        this.engine = engine;
        this.unitOfWork = unitOfWork;
        this.clock = clock;
    }

    @Override
    public int sweep() {
        List<SagaId> due = unitOfWork.inTransaction(() -> sagas.findDueAwaitingLoan(clock.instant(), BATCH));
        int handled = 0;
        for (SagaId id : due) {
            try {
                if (unitOfWork.inTransaction(() -> timeOut(id))) {
                    handled++;
                }
            } catch (RuntimeException e) {
                LOG.warn("Sweeping saga {} failed; it is retried on the next run", id, e);
            }
        }
        return handled;
    }

    /** Re-checks under the lock: a reply may have arrived since the saga was found. */
    private boolean timeOut(SagaId id) {
        Saga saga = sagas.lockById(id).orElse(null);
        if (saga == null || !(saga.state() instanceof AwaitingLoan) || !saga.isDue(clock.instant())) {
            return false;
        }
        var payment = payments.findById(saga.paymentId()).orElseThrow(
                () -> new IllegalStateException("Saga " + id + " has no payment " + saga.paymentId()));
        engine.run(saga, payment, new SagaInput.Timeout());
        return true;
    }
}
