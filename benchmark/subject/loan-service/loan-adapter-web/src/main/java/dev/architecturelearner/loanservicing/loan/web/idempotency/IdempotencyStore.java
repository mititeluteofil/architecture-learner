package dev.architecturelearner.loanservicing.loan.web.idempotency;

import org.springframework.http.ResponseEntity;

import java.util.Optional;

/** Stores the response of the first request per Idempotency-Key (ADR-0015). Replaced by a table in P5. */
public interface IdempotencyStore {

    Optional<Entry> find(String key);

    void save(String key, Entry entry);

    record Entry(String requestHash, ResponseEntity<?> response) {}
}
