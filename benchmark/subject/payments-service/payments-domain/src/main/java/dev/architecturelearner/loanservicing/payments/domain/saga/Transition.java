package dev.architecturelearner.loanservicing.payments.domain.saga;

import java.util.List;

/** The next state and what to do for it. */
public record Transition(SagaState next, List<SagaEffect> effects) {

    public Transition {
        effects = List.copyOf(effects);
    }

    public boolean isIgnored() {
        return effects.stream().anyMatch(SagaEffect.Ignored.class::isInstance);
    }
}
