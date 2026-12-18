package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import java.util.UUID;

/** Where replies are written, in the caller's transaction. loan-bootstrap plugs the JDBC outbox in here. */
public interface ReplyOutbox {

    void append(UUID aggregateId, String eventType, String payloadJson, String headersJson);
}
