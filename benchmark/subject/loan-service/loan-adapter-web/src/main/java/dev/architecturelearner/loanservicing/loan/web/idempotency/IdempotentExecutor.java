package dev.architecturelearner.loanservicing.loan.web.idempotency;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.springframework.http.ResponseEntity;

import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.HexFormat;
import java.util.function.Supplier;

/** Runs a POST once per Idempotency-Key; replays the stored 2xx response for the same request. */
public final class IdempotentExecutor {

    private static final int STRIPES = 64;

    /** Runs work in one transaction, so the stored response commits with the use case (ADR-0015). */
    public interface TransactionWrapper {
        <T> T inTransaction(Supplier<T> work);

        TransactionWrapper NONE = new TransactionWrapper() {
            @Override
            public <T> T inTransaction(Supplier<T> work) {
                return work.get();
            }
        };
    }

    private final IdempotencyStore store;
    private final ObjectMapper mapper;
    private final TransactionWrapper transaction;
    private final Object[] locks = new Object[STRIPES];

    public IdempotentExecutor(IdempotencyStore store, ObjectMapper mapper) {
        this(store, mapper, TransactionWrapper.NONE);
    }

    public IdempotentExecutor(IdempotencyStore store, ObjectMapper mapper, TransactionWrapper transaction) {
        this.store = store;
        this.mapper = mapper;
        this.transaction = transaction;
        for (int i = 0; i < STRIPES; i++) {
            locks[i] = new Object();
        }
    }

    /** The operation names the use case and its path variables, so a key can't be reused across them. */
    @SuppressWarnings("unchecked")
    public <T> ResponseEntity<T> execute(String key, String operation, Object request,
                                         Supplier<ResponseEntity<T>> action) {
        if (key == null) {
            return action.get();
        }
        String hash = hash(operation, request);
        // The lock is taken outside the transaction so the commit happens before a replay can look the key up.
        synchronized (locks[Math.floorMod(key.hashCode(), STRIPES)]) {
            return transaction.inTransaction(() -> {
                var existing = store.find(key);
                if (existing.isPresent()) {
                    if (!existing.get().requestHash().equals(hash)) {
                        throw new IdempotencyConflict(key);
                    }
                    return (ResponseEntity<T>) existing.get().response();
                }
                ResponseEntity<T> response = action.get();
                if (response.getStatusCode().is2xxSuccessful()) {
                    store.save(key, new IdempotencyStore.Entry(hash, response));
                }
                return response;
            });
        }
    }

    private String hash(String operation, Object request) {
        try {
            String body = request == null ? "" : mapper.writeValueAsString(request);
            MessageDigest digest = MessageDigest.getInstance("SHA-256");
            return HexFormat.of().formatHex(digest.digest((operation + "\n" + body).getBytes(StandardCharsets.UTF_8)));
        } catch (JsonProcessingException | NoSuchAlgorithmException e) {
            throw new IllegalStateException(e);
        }
    }
}
