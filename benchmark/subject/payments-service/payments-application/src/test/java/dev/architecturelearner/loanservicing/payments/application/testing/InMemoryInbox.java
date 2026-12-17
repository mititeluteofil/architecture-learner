package dev.architecturelearner.loanservicing.payments.application.testing;

import dev.architecturelearner.loanservicing.payments.application.port.out.Inbox;

import java.util.HashSet;
import java.util.Set;
import java.util.UUID;

public final class InMemoryInbox implements Inbox {

    private final Set<UUID> seen = new HashSet<>();

    @Override
    public boolean firstDelivery(UUID messageId) {
        return seen.add(messageId);
    }

    public int size() {
        return seen.size();
    }
}
