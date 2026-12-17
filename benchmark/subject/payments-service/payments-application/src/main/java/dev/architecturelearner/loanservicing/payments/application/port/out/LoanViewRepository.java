package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanView;

import java.time.Instant;
import java.util.Optional;

public interface LoanViewRepository {

    /** Inserts or updates; a null currency keeps the stored one. An older event never overwrites a newer one. */
    void upsert(LoanId loanId, String currency, String state, Instant at);

    Optional<LoanView> find(LoanId loanId);
}
