package dev.architecturelearner.loanservicing.loan.bootstrap;

import org.springframework.stereotype.Component;
import org.springframework.transaction.annotation.Transactional;

import java.util.function.Supplier;

/**
 * Runs one use case in one database transaction, so the use-case services stay free of framework annotations
 * (ADR-0012). The loan save and the outbox insert of ADR-0020 commit or roll back together here. It joins a
 * transaction that is already open, such as the idempotency store's, so the stored response shares the fate of
 * the use case.
 */
@Component
public class TransactionBoundary {

    @Transactional
    public <T> T required(Supplier<T> work) {
        return work.get();
    }
}
