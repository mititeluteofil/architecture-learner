package dev.architecturelearner.loanservicing.payments.adapter.web.contract;

import dev.architecturelearner.loanservicing.payments.adapter.web.IdempotentRequests;
import dev.architecturelearner.loanservicing.payments.adapter.web.PaymentDtoMapper;
import dev.architecturelearner.loanservicing.payments.adapter.web.WebJsonConfiguration;
import dev.architecturelearner.loanservicing.payments.application.port.out.IdempotencyStore;
import dev.architecturelearner.loanservicing.payments.application.testing.InMemoryIdempotencyStore;
import dev.architecturelearner.loanservicing.payments.application.testing.MutableClock;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Import;

/** The beans the controller needs besides the mocked use cases. */
@TestConfiguration
@Import({PaymentDtoMapper.class, IdempotentRequests.class, WebJsonConfiguration.class})
class ContractTestBeans {

    @Bean
    IdempotencyStore idempotencyStore() {
        return new InMemoryIdempotencyStore(MutableClock.at("2026-03-01T10:00:00Z"));
    }
}
