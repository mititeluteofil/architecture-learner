package dev.architecturelearner.loanservicing.loan.domain.error;

import java.util.Objects;

/** A command is not allowed from the loan's current state (ADR-0003). */
public final class IllegalTransition extends DomainException {

    public static final String CODE = "illegal-transition";

    private final String from;
    private final String to;

    public IllegalTransition(String from, String to) {
        super("Illegal transition from " + from + " to " + to);
        this.from = Objects.requireNonNull(from, "from");
        this.to = Objects.requireNonNull(to, "to");
    }

    public String from() {
        return from;
    }

    public String to() {
        return to;
    }

    @Override
    public String code() {
        return CODE;
    }
}
