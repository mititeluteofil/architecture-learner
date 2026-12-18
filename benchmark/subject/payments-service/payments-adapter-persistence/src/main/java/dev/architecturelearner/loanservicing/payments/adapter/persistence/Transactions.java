package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import org.springframework.transaction.support.TransactionSynchronizationManager;

final class Transactions {

    private Transactions() {
    }

    /** Writes that belong together must not be committed on their own. */
    static void requireActive(String what) {
        if (!TransactionSynchronizationManager.isActualTransactionActive()) {
            throw new IllegalStateException(what + " needs the surrounding use case's transaction, but none is active");
        }
    }
}
