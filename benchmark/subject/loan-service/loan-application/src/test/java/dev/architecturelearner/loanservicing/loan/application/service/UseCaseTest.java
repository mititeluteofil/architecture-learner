package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.ExchangeRates;
import dev.architecturelearner.loanservicing.loan.application.testing.FixedClock;
import dev.architecturelearner.loanservicing.loan.application.testing.InMemoryLoanRepository;
import dev.architecturelearner.loanservicing.loan.application.testing.RecordingEventPublisher;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.HashMap;
import java.util.Map;
import java.util.Optional;
import java.util.UUID;

/** Wires every service by hand against the in-memory adapters. */
abstract class UseCaseTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final Currency USD = Currency.getInstance("USD");
    static final LocalDate START = LocalDate.of(2025, 1, 10);

    final InMemoryLoanRepository repository = new InMemoryLoanRepository();
    final RecordingEventPublisher publisher = new RecordingEventPublisher();
    final FixedClock clock = new FixedClock(START);
    final Map<Currency, BigDecimal> usdRates = new HashMap<>();
    final ExchangeRates rates = (from, to) -> to.equals(EUR) ? Optional.ofNullable(usdRates.get(from)) : Optional.empty();

    OriginateLoan originate() {
        return new OriginateLoanService(repository, publisher);
    }

    ActivateLoan activate() {
        return new ActivateLoanService(repository, publisher, clock);
    }

    ApplyPayment applyPayment() {
        return new ApplyPaymentService(repository, publisher, rates, clock);
    }

    EvaluateDelinquency evaluate() {
        return new EvaluateDelinquencyService(repository, publisher, clock, DelinquencyPolicy.standard());
    }

    CloseLoan close() {
        return new CloseLoanService(repository, publisher, clock);
    }

    GetLoan get() {
        return new GetLoanService(repository);
    }

    static Money eur(String v) {
        return new Money(new BigDecimal(v), EUR);
    }

    static Money usd(String v) {
        return new Money(new BigDecimal(v), USD);
    }

    LoanId originated() {
        Loan loan = originate().execute(new OriginateLoan.Command(new BorrowerId(UUID.randomUUID()), eur("1000.00"),
                InterestRate.ofPercent("12"), new Term(3), START));
        return loan.id();
    }

    LoanId activated() {
        LoanId id = originated();
        activate().execute(new ActivateLoan.Command(id));
        return id;
    }

    ApplyPayment.Command payment(LoanId id, Money amount) {
        return new ApplyPayment.Command(id, PaymentId.newId(), amount);
    }
}
