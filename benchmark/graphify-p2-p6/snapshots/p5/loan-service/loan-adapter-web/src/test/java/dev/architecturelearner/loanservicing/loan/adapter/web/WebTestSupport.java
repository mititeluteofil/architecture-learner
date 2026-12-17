package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore;
import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore.StoredResponse;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Import;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;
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

    static Loan draftLoan() {
        return Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()),
                new Money(new BigDecimal("1000.00"), Currency.getInstance("EUR")),
                new InterestRate(new BigDecimal("12")), new Term(12), LocalDate.of(2030, 2, 1));
    }
}
