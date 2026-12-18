package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;

final class PersistenceFixtures {

    private PersistenceFixtures() {
    }

    /** A serializer that needs no messaging adapter: the type is the event class, the payload its loan id. */
    static OutboxEventSerializer serializer() {
        return (LoanEvent event) -> new OutboxEventSerializer.Serialized(
            "loan." + event.getClass().getSimpleName() + ".v1",
            "{\"loanId\":\"" + event.loanId() + "\"}",
            "{}");
    }
}
