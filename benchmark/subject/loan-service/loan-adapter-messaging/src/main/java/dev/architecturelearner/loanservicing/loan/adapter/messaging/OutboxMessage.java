package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import java.time.Instant;
import java.util.UUID;

/** One outbox row as the relay sees it. {@code payload} and {@code headers} are JSON text. */
public record OutboxMessage(UUID id, String aggregateType, UUID aggregateId, String eventType, String payload,
                            String headers, Instant occurredAt, int attempts) {}
