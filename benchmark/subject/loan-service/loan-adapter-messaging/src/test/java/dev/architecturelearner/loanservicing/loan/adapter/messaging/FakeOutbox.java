package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import java.time.Instant;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;

/** In-memory {@link Outbox} that records what the relay and the janitor did. */
class FakeOutbox implements Outbox {

    final List<Message> pending = new ArrayList<>();
    final List<UUID> published = new ArrayList<>();
    final Map<UUID, Integer> failures = new LinkedHashMap<>();
    Instant deletedBefore;
    int deleteResult;
    RuntimeException markPublishedFails;

    @Override
    public List<Message> lockBatch(int limit) {
        return List.copyOf(pending.subList(0, Math.min(limit, pending.size())));
    }

    @Override
    public void markPublished(UUID id) {
        if (markPublishedFails != null) {
            throw markPublishedFails;
        }
        published.add(id);
    }

    @Override
    public void recordFailure(UUID id) {
        failures.merge(id, 1, Integer::sum);
    }

    @Override
    public int deletePublishedBefore(Instant cutoff) {
        deletedBefore = cutoff;
        return deleteResult;
    }

    static Message message(UUID aggregate, String type) {
        return new Message(UUID.randomUUID(), "Loan", aggregate, type, "{\"loanId\":\"" + aggregate + "\"}",
                Instant.parse("2026-03-01T10:00:00.123456Z"));
    }
}
