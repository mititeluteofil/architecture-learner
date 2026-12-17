package dev.architecturelearner.loanservicing.payments.application.testing;

import dev.architecturelearner.loanservicing.payments.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;

import java.time.Instant;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.Optional;
import java.util.UUID;
import java.util.concurrent.ConcurrentHashMap;

/** Keeps sagas as stored snapshots, with the same version check as the database. */
public final class InMemorySagaRepository implements SagaRepository {

    private final Map<UUID, PaymentAllocationSaga> stored = new ConcurrentHashMap<>();

    @Override
    public synchronized void save(PaymentAllocationSaga saga) {
        PaymentAllocationSaga current = stored.get(saga.id());
        long storedVersion = current == null ? 0 : current.version();
        if (storedVersion != saga.version()) {
            throw new ConcurrentModification(saga.id());
        }
        stored.put(saga.id(), PaymentAllocationSaga.reconstitute(saga.id(), saga.paymentId(), saga.loanId(),
                saga.amount(), saga.state(), saga.version() + 1));
    }

    @Override
    public Optional<PaymentAllocationSaga> findById(UUID id) {
        return Optional.ofNullable(stored.get(id)).map(InMemorySagaRepository::copy);
    }

    @Override
    public Optional<PaymentAllocationSaga> findByPaymentId(UUID paymentId) {
        return stored.values().stream().filter(s -> s.paymentId().equals(paymentId)).findFirst()
                .map(InMemorySagaRepository::copy);
    }

    @Override
    public List<PaymentAllocationSaga> lockTimedOut(Instant now, int limit) {
        List<PaymentAllocationSaga> due = new ArrayList<>();
        for (PaymentAllocationSaga saga : stored.values()) {
            if (saga.state() instanceof SagaState.AwaitingLoan waiting && !waiting.deadline().isAfter(now)
                    && due.size() < limit) {
                due.add(copy(saga));
            }
        }
        return due;
    }

    public List<PaymentAllocationSaga> all() {
        return stored.values().stream().map(InMemorySagaRepository::copy).toList();
    }

    private static PaymentAllocationSaga copy(PaymentAllocationSaga saga) {
        return PaymentAllocationSaga.reconstitute(saga.id(), saga.paymentId(), saga.loanId(), saga.amount(),
                saga.state(), saga.version());
    }
}
