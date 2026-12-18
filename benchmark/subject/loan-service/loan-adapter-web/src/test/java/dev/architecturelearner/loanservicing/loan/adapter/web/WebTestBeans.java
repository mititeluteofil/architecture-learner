package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore;
import dev.architecturelearner.loanservicing.loan.application.testing.InMemoryIdempotencyStore;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Import;

/** What the slices need besides the controllers: mapper, idempotency, JSON rules and a store with a movable clock. */
@TestConfiguration
@Import({LoanDtoMapper.class, IdempotentRequests.class, WebJsonConfiguration.class})
class WebTestBeans {

    @Bean
    MutableClock clock() {
        return new MutableClock();
    }

    @Bean
    IdempotencyStore idempotencyStore(MutableClock clock) {
        return new InMemoryIdempotencyStore(clock);
    }
}
