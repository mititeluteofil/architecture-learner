package dev.architecturelearner.loanservicing.payments.application.port.out;

import java.util.function.Supplier;

/** Runs work in one database transaction, for services that need one transaction per item (the sweepers). */
public interface UnitOfWork {

    <T> T inTransaction(Supplier<T> work);
}
