package dev.architecturelearner.loanservicing.payments.application.testing;

import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViews;

import java.util.Currency;
import java.util.HashMap;
import java.util.Map;
import java.util.Optional;
import java.util.UUID;

public final class InMemoryLoanViews implements LoanViews {

    private final Map<UUID, LoanView> views = new HashMap<>();

    @Override
    public void upsert(UUID loanId, String state, Currency currency) {
        LoanView old = views.get(loanId);
        Currency kept = currency != null ? currency : old == null ? null : old.currency();
        views.put(loanId, new LoanView(loanId, kept, state));
    }

    @Override
    public Optional<LoanView> find(UUID loanId) {
        return Optional.ofNullable(views.get(loanId));
    }
}
