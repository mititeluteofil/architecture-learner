package dev.architecturelearner.loanservicing.payments.bootstrap;

import dev.architecturelearner.loanservicing.payments.application.port.out.UnitOfWork;
import org.springframework.stereotype.Component;
import org.springframework.transaction.annotation.Transactional;

import java.util.function.Supplier;

/**
 * Runs work in one database transaction, so the use-case services stay free of framework annotations (ADR-0012).
 * The saga's new state, the payment, the refund and the outbox rows of ADR-0020 commit or roll back together here.
 * It joins a transaction that is already open, such as the idempotency store's. It is also the {@link UnitOfWork} of
 * the sweepers, which need one transaction per saga.
 */
@Component
public class TransactionBoundary implements UnitOfWork {

    @Transactional
    public <T> T required(Supplier<T> work) {
        return work.get();
    }

    @Override
    @Transactional
    public <T> T inTransaction(Supplier<T> work) {
        return work.get();
    }
}
