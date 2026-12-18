package dev.architecturelearner.loanservicing.payments.application.port.out;

import java.util.function.Supplier;

/** Runs work in one transaction (joins one that is already running). Owned by bootstrap, like loan-service. */
public interface UnitOfWork {

    <T> T inTransaction(Supplier<T> work);
}
