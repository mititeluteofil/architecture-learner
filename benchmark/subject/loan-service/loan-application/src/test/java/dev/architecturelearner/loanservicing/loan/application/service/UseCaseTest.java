package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.fixture.FixedClock;
import dev.architecturelearner.loanservicing.loan.application.fixture.InMemoryLoanRepository;
import dev.architecturelearner.loanservicing.loan.application.fixture.RecordingLoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.fixture.StubExchangeRates;
import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanActivated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanClosed;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanCured;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanDelinquent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanOriginated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanPaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.event.PaymentApplied;
import dev.architecturelearner.loanservicing.loan.domain.model.Active;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.Closed;
import dev.architecturelearner.loanservicing.loan.domain.model.Delinquent;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("Use cases against in-memory adapters")
class UseCaseTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final Currency USD = Currency.getInstance("USD");
    static final LocalDate START = LocalDate.of(2025, 1, 1);
    static final LocalDate FIRST_DUE = LocalDate.of(2025, 2, 1);

    InMemoryLoanRepository repository;
    RecordingLoanEventPublisher publisher;
    FixedClock clock;
    StubExchangeRates rates;
    OriginateLoan originate;
    ActivateLoan activate;
    ApplyPayment applyPayment;
    EvaluateDelinquency evaluate;
    CloseLoan close;
    GetLoan get;

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    @BeforeEach
    void wire() {
        repository = new InMemoryLoanRepository();
        publisher = new RecordingLoanEventPublisher();
        clock = new FixedClock(START);
        rates = new StubExchangeRates(new BigDecimal("0.5"));
        originate = new OriginateLoanService(repository, publisher);
        activate = new ActivateLoanService(repository, publisher, clock);
        applyPayment = new ApplyPaymentService(repository, publisher, rates, clock);
        evaluate = new EvaluateDelinquencyService(repository, publisher, clock, DelinquencyPolicy.STANDARD);
        close = new CloseLoanService(repository, publisher, clock);
        get = new GetLoanService(repository);
    }

    LoanId originated() {
        return originate.originate(new OriginateLoan.Command(new BorrowerId(UUID.randomUUID()), eur("1200"),
            new InterestRate(BigDecimal.ZERO), new Term(12), FIRST_DUE));
    }

    LoanId active() {
        LoanId id = originated();
        activate.activate(new ActivateLoan.Command(id));
        return id;
    }

    PaymentApplication pay(LoanId id, Money amount) {
        return applyPayment.apply(new ApplyPayment.Command(id, new PaymentId(UUID.randomUUID()), amount));
    }

    @Test
    @DisplayName("originate saves a draft loan with its schedule and publishes LoanOriginated")
    void originate_saves_and_publishes() {
        LoanId id = originated();
        Loan loan = get.get(new GetLoan.Query(id));
        assertThat(loan.schedule().installments()).hasSize(12);
        assertThat(publisher.published()).singleElement().isInstanceOf(LoanOriginated.class);
        assertThat(loan.pullEvents()).isEmpty();
    }

    @Test
    @DisplayName("activate dates the loan from the clock and publishes LoanActivated")
    void activate_uses_clock() {
        LoanId id = originated();
        activate.activate(new ActivateLoan.Command(id));
        assertThat(get.get(new GetLoan.Query(id)).state()).isEqualTo(new Active(START));
        assertThat(publisher.published()).last().isInstanceOf(LoanActivated.class);
    }

    @Test
    @DisplayName("apply payment allocates, saves and publishes PaymentApplied")
    void apply_payment() {
        LoanId id = active();
        PaymentApplication result = pay(id, eur("250"));
        assertThat(result.applied()).isEqualTo(eur("250"));
        assertThat(result.excess()).isEqualTo(Money.zero(EUR));
        assertThat(get.get(new GetLoan.Query(id)).outstandingBalance()).isEqualTo(eur("950"));
        assertThat(publisher.published()).last().isInstanceOf(PaymentApplied.class);
    }

    @Test
    @DisplayName("paying everything with extra returns the excess and publishes LoanPaidInFull")
    void pay_in_full_with_excess() {
        LoanId id = active();
        PaymentApplication result = pay(id, eur("1300"));
        assertThat(result.excess()).isEqualTo(eur("100"));
        assertThat(get.get(new GetLoan.Query(id)).state()).isEqualTo(new PaidInFull(START));
        assertThat(publisher.published()).last().isInstanceOf(LoanPaidInFull.class);
    }

    @Test
    @DisplayName("a payment in another currency is converted at the fetched rate and retried once")
    void currency_mismatch_converts_and_retries() {
        LoanId id = active();
        PaymentApplication result = pay(id, new Money(new BigDecimal("200"), USD));
        assertThat(rates.calls()).isEqualTo(1);
        assertThat(result.applied()).isEqualTo(eur("100"));
        assertThat(get.get(new GetLoan.Query(id)).outstandingBalance()).isEqualTo(eur("1100"));
    }

    @Test
    @DisplayName("a payment in the loan currency does not fetch a rate")
    void same_currency_no_rate() {
        pay(active(), eur("10"));
        assertThat(rates.calls()).isZero();
    }

    @Test
    @DisplayName("evaluate delinquency marks a loan 30 days past due delinquent, and cures it once paid up")
    void delinquency_and_cure() {
        LoanId id = active();
        clock.setDay(FIRST_DUE.plusDays(29));
        evaluate.evaluate(new EvaluateDelinquency.Command(id));
        assertThat(get.get(new GetLoan.Query(id)).state()).isEqualTo(new Active(START));

        clock.setDay(FIRST_DUE.plusDays(30));
        evaluate.evaluate(new EvaluateDelinquency.Command(id));
        assertThat(get.get(new GetLoan.Query(id)).state()).isEqualTo(new Delinquent(FIRST_DUE.plusDays(30), 30));
        assertThat(publisher.published()).last().isInstanceOf(LoanDelinquent.class);

        pay(id, eur("100"));
        evaluate.evaluate(new EvaluateDelinquency.Command(id));
        assertThat(get.get(new GetLoan.Query(id)).state()).isEqualTo(new Active(FIRST_DUE.plusDays(30)));
        assertThat(publisher.published()).last().isInstanceOf(LoanCured.class);
    }

    @Test
    @DisplayName("close works once the loan is paid in full and publishes LoanClosed")
    void close_after_paid() {
        LoanId id = active();
        pay(id, eur("1200"));
        close.close(new CloseLoan.Command(id));
        assertThat(get.get(new GetLoan.Query(id)).state()).isEqualTo(new Closed(START));
        assertThat(publisher.published()).last().isInstanceOf(LoanClosed.class);
    }

    @Test
    @DisplayName("domain refusals propagate and nothing is published")
    void refusal_publishes_nothing() {
        LoanId id = active();
        int before = publisher.published().size();
        assertThatThrownBy(() -> close.close(new CloseLoan.Command(id))).isInstanceOf(IllegalTransition.class);
        assertThat(publisher.published()).hasSize(before);
    }

    @Test
    @DisplayName("an unknown loan is reported as LoanNotFound by every use case")
    void unknown_loan() {
        LoanId id = LoanId.newId();
        assertThatThrownBy(() -> get.get(new GetLoan.Query(id))).isInstanceOf(LoanNotFound.class);
        assertThatThrownBy(() -> activate.activate(new ActivateLoan.Command(id))).isInstanceOf(LoanNotFound.class);
        assertThatThrownBy(() -> pay(id, eur("1"))).isInstanceOf(LoanNotFound.class);
        assertThatThrownBy(() -> evaluate.evaluate(new EvaluateDelinquency.Command(id)))
            .isInstanceOf(LoanNotFound.class);
        assertThatThrownBy(() -> close.close(new CloseLoan.Command(id))).isInstanceOf(LoanNotFound.class);
    }
}
