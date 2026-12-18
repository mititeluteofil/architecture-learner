package dev.architecturelearner.loanservicing.loan.domain.error;

public final class IllegalTransition extends DomainException {
    private final String from;
    private final String to;

    public IllegalTransition(String from, String to) {
        super("Cannot move loan from " + from + " to " + to);
        this.from = from;
        this.to = to;
    }

    public String from() {
        return from;
    }

    public String to() {
        return to;
    }

    @Override
    public String code() {
        return "illegal-transition";
    }
}
