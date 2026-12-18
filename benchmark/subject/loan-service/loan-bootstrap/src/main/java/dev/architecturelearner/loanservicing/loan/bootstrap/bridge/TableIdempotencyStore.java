package dev.architecturelearner.loanservicing.loan.bootstrap.bridge;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.adapter.persistence.JdbcIdempotencyStore;
import dev.architecturelearner.loanservicing.loan.web.idempotency.IdempotencyStore;
import org.springframework.http.ResponseEntity;

import java.util.Optional;

/**
 * Stores the web adapter's idempotent responses in the {@code idempotency_keys} table. Only status and body are
 * kept (the table has no headers column), so a replayed 201 does not carry the original Location header.
 */
final class TableIdempotencyStore implements IdempotencyStore {

    private final JdbcIdempotencyStore store;
    private final ObjectMapper mapper;

    TableIdempotencyStore(JdbcIdempotencyStore store, ObjectMapper mapper) {
        this.store = store;
        this.mapper = mapper;
    }

    @Override
    public Optional<Entry> find(String key) {
        return store.find(key).map(stored -> new Entry(stored.requestHash(),
            ResponseEntity.status(stored.responseStatus()).body(readBody(stored.responseBodyJson()))));
    }

    @Override
    public void save(String key, Entry entry) {
        ResponseEntity<?> response = entry.response();
        store.save(key, new JdbcIdempotencyStore.Stored(entry.requestHash(), response.getStatusCode().value(),
            writeBody(response.getBody())));
    }

    private JsonNode readBody(String json) {
        try {
            return json == null ? null : mapper.readTree(json);
        } catch (JsonProcessingException e) {
            throw new IllegalStateException("Stored idempotent response is not JSON", e);
        }
    }

    private String writeBody(Object body) {
        try {
            return body == null ? null : mapper.writeValueAsString(body);
        } catch (JsonProcessingException e) {
            throw new IllegalStateException(e);
        }
    }
}
