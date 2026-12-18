package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import java.time.Instant;
import java.util.UUID;

/** One outbox row as the relay sees it. {@code envelope} and {@code headers} are JSON text. */
public record OutboxMessage(UUID id, String topic, String messageKey, String eventType, String envelope,
                            String headers, Instant occurredAt, int attempts) {}
