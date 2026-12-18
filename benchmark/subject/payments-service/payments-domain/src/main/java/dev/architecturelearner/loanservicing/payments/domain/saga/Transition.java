package dev.architecturelearner.loanservicing.payments.domain.saga;

import java.util.List;

/** The result of handling one input: the saga afterwards, the effects to run, and whether anything changed. */
public record Transition(PaymentAllocationSaga saga, List<SagaEffect> effects, boolean changed) {

    public Transition {
        effects = List.copyOf(effects);
    }

    static Transition ignored(PaymentAllocationSaga saga) {
        return new Transition(saga, List.of(), false);
    }

    static Transition to(PaymentAllocationSaga saga, SagaEffect... effects) {
        return new Transition(saga, List.of(effects), true);
    }
}
