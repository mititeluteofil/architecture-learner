package dev.architecturelearner.loanservicing.payments.application.fixture;

import dev.architecturelearner.loanservicing.payments.application.port.out.UnitOfWork;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundId;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;

import java.util.LinkedHashMap;
import java.util.Map;
import java.util.function.Supplier;

/** A transaction over {@link InMemoryStore}: on an exception everything the work changed is put back. */
final class DirectUnitOfWork implements UnitOfWork {

    private final InMemoryStore store;

    DirectUnitOfWork(InMemoryStore store) {
        this.store = store;
    }

    @Override
    public <T> T inTransaction(Supplier<T> work) {
        Map<PaymentId, Payment> payments = new LinkedHashMap<>(store.payments);
        Map<SagaId, PaymentAllocationSaga> sagas = new LinkedHashMap<>(store.sagas);
        Map<RefundId, Refund> refunds = new LinkedHashMap<>(store.refunds);
        try {
            return work.get();
        } catch (RuntimeException e) {
            store.payments.clear();
            store.payments.putAll(payments);
            store.sagas.clear();
            store.sagas.putAll(sagas);
            store.refunds.clear();
            store.refunds.putAll(refunds);
            throw e;
        }
    }
}
