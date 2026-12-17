package dev.architecturelearner.loanservicing.payments.adapter.web;

import dev.architecturelearner.loanservicing.payments.application.port.out.IdempotencyStore;
import dev.architecturelearner.loanservicing.payments.application.port.out.IdempotencyStore.StoredResponse;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Import;

import java.util.concurrent.ConcurrentHashMap;
import java.util.function.Supplier;

/** Imported by every web slice test: the idempotency beans, with a trivial map-backed store. */
@TestConfiguration
@Import({IdempotentExecution.class, StrictStringsConfig.class})
class WebTestSupport {

    @Bean
    IdempotencyStore idempotencyStore() {
        var map = new ConcurrentHashMap<String, StoredResponse>();
        return new IdempotencyStore() {
            @Override
            public StoredResponse computeIfAbsent(String key, Supplier<StoredResponse> action) {
                return map.computeIfAbsent(key, k -> action.get());
            }
        };
    }
}
