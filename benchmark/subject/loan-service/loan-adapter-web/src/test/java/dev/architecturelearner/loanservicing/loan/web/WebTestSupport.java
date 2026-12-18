package dev.architecturelearner.loanservicing.loan.web;

import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import dev.architecturelearner.loanservicing.loan.web.idempotency.IdempotencyStore;
import dev.architecturelearner.loanservicing.loan.web.idempotency.InMemoryIdempotencyStore;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Import;

import java.math.BigDecimal;
import java.time.Clock;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

@TestConfiguration
@Import(WebConfiguration.class)
class WebTestSupport {

    static final Currency EUR = Currency.getInstance("EUR");

    @Bean
    IdempotencyStore idempotencyStore() {
        return new InMemoryIdempotencyStore(Clock.systemUTC());
    }

    static Loan draftLoan() {
        return Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()),
            new Money(new BigDecimal("1250"), EUR), new InterestRate(new BigDecimal("5")), new Term(3),
            LocalDate.of(2030, 1, 1));
    }

    static String originateJson(String amount) {
        return """
            {"borrowerId":"%s","principal":{"amount":"%s","currency":"EUR"},
             "annualInterestRatePercent":5,"termMonths":3,"firstDueDate":"2030-01-01"}
            """.formatted(UUID.randomUUID(), amount);
    }

    static String paymentJson(String amount) {
        return """
            {"amount":{"amount":"%s","currency":"EUR"}}
            """.formatted(amount);
    }
}
