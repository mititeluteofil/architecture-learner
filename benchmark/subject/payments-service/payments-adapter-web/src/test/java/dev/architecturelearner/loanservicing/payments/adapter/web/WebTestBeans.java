package dev.architecturelearner.loanservicing.payments.adapter.web;

import dev.architecturelearner.loanservicing.payments.application.port.out.IdempotencyStore;
import dev.architecturelearner.loanservicing.payments.application.testing.InMemoryIdempotencyStore;
import dev.architecturelearner.loanservicing.payments.application.testing.MutableClock;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Import;

/** What the slices need besides the controller: mapper, idempotency and the JSON rules. */
@TestConfiguration
@Import({PaymentDtoMapper.class, IdempotentRequests.class, WebJsonConfiguration.class})
class WebTestBeans {

    @Bean
    IdempotencyStore idempotencyStore() {
        return new InMemoryIdempotencyStore(MutableClock.at("2026-03-01T10:00:00Z"));
    }
}
