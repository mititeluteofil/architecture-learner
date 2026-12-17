package dev.architecturelearner.loanservicing.payments.adapter.web;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.out.IdempotencyStore;
import jakarta.servlet.http.HttpServletRequest;
import org.springframework.stereotype.Component;

import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.HexFormat;
import java.util.function.Supplier;

/**
 * Runs a POST at most once per {@code Idempotency-Key} (ADR-0015). The request hash is SHA-256 over method, path
 * and canonical JSON body, so one key cannot be reused on another loan or endpoint. Only successful responses
 * are stored; a failed request can be retried with the same key. Without a key the action simply runs.
 */
@Component
public class IdempotentRequests {

    /** Status and body to answer with, whether freshly produced or replayed. */
    public record Outcome<R>(int status, R body) {
    }

    private final IdempotencyStore store;
    private final ObjectMapper json;
    private final HttpServletRequest request;

    public IdempotentRequests(IdempotencyStore store, ObjectMapper json, HttpServletRequest request) {
        this.store = store;
        this.json = json;
        this.request = request;
    }

    public <R> Outcome<R> execute(String key, Object requestBody, Class<R> responseType, int successStatus,
                                  Supplier<R> action) {
        if (key == null) {
            return new Outcome<>(successStatus, action.get());
        }
        String hash = hash(requestBody);
        IdempotencyStore.Entry entry = store.getOrStore(key, hash, () -> {
            R body = action.get();
            return new IdempotencyStore.Response(successStatus, body == null ? null : write(body));
        });
        if (!entry.requestHash().equals(hash)) {
            throw new IdempotencyConflict(key);
        }
        IdempotencyStore.Response stored = entry.response();
        R body = stored.body() == null || responseType == Void.class ? null : read(stored.body(), responseType);
        return new Outcome<>(stored.status(), body);
    }

    private String hash(Object requestBody) {
        String canonical = request.getMethod() + "\n" + request.getRequestURI() + "\n"
                + (requestBody == null ? "" : write(requestBody));
        try {
            byte[] digest = MessageDigest.getInstance("SHA-256").digest(canonical.getBytes(StandardCharsets.UTF_8));
            return HexFormat.of().formatHex(digest);
        } catch (NoSuchAlgorithmException e) {
            throw new IllegalStateException(e);
        }
    }

    private String write(Object value) {
        try {
            return json.writeValueAsString(value);
        } catch (JsonProcessingException e) {
            throw new IllegalStateException("Cannot serialize " + value.getClass().getSimpleName(), e);
        }
    }

    private <R> R read(String body, Class<R> type) {
        try {
            return json.readValue(body, type);
        } catch (JsonProcessingException e) {
            throw new IllegalStateException("Cannot read stored response", e);
        }
    }
}
