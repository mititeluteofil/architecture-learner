package dev.architecturelearner.loanservicing.loan.adapter.web;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore;
import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore.StoredResponse;
import org.springframework.http.ResponseEntity;
import org.springframework.stereotype.Component;

import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.HexFormat;
import java.util.function.Supplier;

/**
 * Runs a POST at most once per idempotency key (ADR-0015). The stored key is the scope (operation and loan)
 * plus the client's key, so one key used on another endpoint or loan is a different request. Only successful
 * responses are stored, because the store never sees an exception.
 */
@Component
public class IdempotentExecution {

    private final IdempotencyStore store;
    private final ObjectMapper mapper;

    public IdempotentExecution(IdempotencyStore store, ObjectMapper mapper) {
        this.store = store;
        this.mapper = mapper;
    }

    /**
     * @param scope     operation and target, for example {@code payment:<loanId>}
     * @param clientKey the {@code Idempotency-Key} header, or null when the client sent none
     * @param request   the request body (or null); its JSON is hashed, so whitespace does not matter
     */
    public <T> ResponseEntity<T> run(String scope, String clientKey, Object request, Class<T> responseType,
                                     Supplier<ResponseEntity<T>> action) {
        if (clientKey == null) {
            return action.get();
        }
        String key = scope + "|" + clientKey;
        String hash = sha256(json(request));
        StoredResponse stored = store.computeIfAbsent(key, () -> {
            ResponseEntity<T> response = action.get();
            URI location = response.getHeaders().getLocation();
            return new StoredResponse(hash, response.getStatusCode().value(),
                    location == null ? null : location.toString(), json(response.getBody()));
        });
        if (!stored.requestHash().equals(hash)) {
            throw new IdempotencyConflict(clientKey);
        }
        return replay(stored, responseType);
    }

    private <T> ResponseEntity<T> replay(StoredResponse stored, Class<T> responseType) {
        ResponseEntity.BodyBuilder builder = ResponseEntity.status(stored.status());
        if (stored.location() != null) {
            builder.location(URI.create(stored.location()));
        }
        try {
            return builder.body(mapper.readValue(stored.body(), responseType));
        } catch (JsonProcessingException e) {
            throw new IllegalStateException("Stored response cannot be read", e);
        }
    }

    private String json(Object value) {
        try {
            return mapper.writeValueAsString(value);
        } catch (JsonProcessingException e) {
            throw new IllegalStateException("Cannot serialise " + value, e);
        }
    }

    private static String sha256(String text) {
        try {
            return HexFormat.of().formatHex(
                    MessageDigest.getInstance("SHA-256").digest(text.getBytes(StandardCharsets.UTF_8)));
        } catch (NoSuchAlgorithmException e) {
            throw new IllegalStateException(e);
        }
    }
}
