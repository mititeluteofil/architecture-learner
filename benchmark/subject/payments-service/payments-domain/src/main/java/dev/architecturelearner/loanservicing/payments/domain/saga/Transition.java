package dev.architecturelearner.loanservicing.payments.domain.saga;

import java.util.List;

/**
 * The result of feeding a saga one input. An ignored input (duplicate, late, for another command) changes nothing
 * and asks for nothing, so redelivery is harmless.
 */
public record Transition(boolean changed, List<SagaAction> actions) {

    private static final Transition IGNORED = new Transition(false, List.of());

    public Transition {
        actions = List.copyOf(actions);
    }

    public static Transition ignored() {
        return IGNORED;
    }

    public static Transition of(SagaAction... actions) {
        return new Transition(true, List.of(actions));
    }
}
