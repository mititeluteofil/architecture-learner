package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.domain.error.SagaConcurrentModification;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaPolicy;
import dev.architecturelearner.loanservicing.payments.application.port.in.SweepSagas;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.UnitOfWork;

import java.time.Clock;
import java.util.List;

/** Each overdue saga is handled in its own transaction, so one conflict does not hold up the others. */
public final class SweepSagasService implements SweepSagas {

    static final int BATCH = 50;

    private final SagaRepository sagas;
    private final SagaCoordinator coordinator;
    private final UnitOfWork unitOfWork;
    private final Clock clock;

    public SweepSagasService(SagaRepository sagas, PaymentRepository payments, RefundRepository refunds,
                             SagaMessages messages, SagaAlerts alerts, UnitOfWork unitOfWork, Clock clock,
                             SagaPolicy policy) {
        this.sagas = sagas;
        this.coordinator = new SagaCoordinator(sagas, payments, refunds, messages, alerts, clock, policy);
        this.unitOfWork = unitOfWork;
        this.clock = clock;
    }

    @Override
    public int sweep() {
        List<SagaId> due = sagas.findDue(clock.instant(), BATCH);
        int acted = 0;
        for (SagaId id : due) {
            try {
                boolean changed = unitOfWork.inTransaction(() -> sagas.findById(id)
                    .map(saga -> coordinator.apply(saga, new SagaInput.TimerFired(clock.instant())) != saga)
                    .orElse(false));
                if (changed) {
                    acted++;
                }
            } catch (SagaConcurrentModification e) {
                // A reply got there first; the next sweep looks again.
            }
        }
        return acted;
    }
}
