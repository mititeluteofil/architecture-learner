package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.out.ExchangeRates;
import dev.architecturelearner.loanservicing.loan.application.testing.InMemoryLoanRepository;
import dev.architecturelearner.loanservicing.loan.application.testing.RecordingLoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanPaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.event.PaymentApplied;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.Optional;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("ApplyPaymentService")
class ApplyPaymentServiceTest {

    static final LocalDate ON = Fixtures.FIRST_DUE;

    InMemoryLoanRepository repository = new InMemoryLoanRepository();
    RecordingLoanEventPublisher publisher = new RecordingLoanEventPublisher();
    int rateLookups;

    ExchangeRates rate(String rate) {
        return (from, to) -> {
            rateLookups++;
            return rate == null ? Optional.empty() : Optional.of(new BigDecimal(rate));
        };
    }

    ApplyPaymentService service(ExchangeRates rates) {
        return new ApplyPaymentService(repository, publisher, rates);
    }

    ApplyPayment.Command pay(Loan loan, Money amount) {
        return new ApplyPayment.Command(loan.id(), Fixtures.paymentId(), amount, ON);
    }

    @Test
    @DisplayName("applies the payment using the command's date, saves and publishes")
    void happy_path() {
        Loan loan = Fixtures.stored(repository, true);
        ApplyPayment.Command command = pay(loan, Fixtures.eur("30.00"));
        PaymentApplication result = service(rate(null)).handle(command);
        assertThat(result.applied()).isEqualTo(Fixtures.eur("30.00"));
        assertThat(loan.outstanding()).isEqualTo(Fixtures.eur("70.00"));
        assertThat(publisher.published()).containsExactly(
                new PaymentApplied(loan.id(), command.paymentId(), Fixtures.eur("30.00"), Fixtures.eur("0.00"), ON));
        assertThat(rateLookups).isZero();
    }

    @Test
    @DisplayName("a payment clearing the loan publishes PaymentApplied then LoanPaidInFull")
    void paid_in_full() {
        Loan loan = Fixtures.stored(repository, true);
        service(rate(null)).handle(pay(loan, Fixtures.eur("100.00")));
        assertThat(publisher.published()).extracting(e -> (Object) e.getClass())
                .containsExactly(PaymentApplied.class, LoanPaidInFull.class);
    }

    @Test
    @DisplayName("unknown loan is not found")
    void not_found() {
        ApplyPayment.Command command = new ApplyPayment.Command(LoanId.newId(), Fixtures.paymentId(),
                Fixtures.eur("1.00"), ON);
        assertThatThrownBy(() -> service(rate(null)).handle(command)).isInstanceOf(LoanNotFound.class);
    }

    @Test
    @DisplayName("a failed save publishes nothing")
    void failed_save() {
        Loan loan = Fixtures.stored(repository, true);
        repository.failOnSave(new IllegalStateException("db down"));
        assertThatThrownBy(() -> service(rate(null)).handle(pay(loan, Fixtures.eur("10.00"))))
                .isInstanceOf(IllegalStateException.class);
        assertThat(publisher.published()).isEmpty();
    }

    @Test
    @DisplayName("a payment in another currency is converted and retried once (ADR-0001)")
    void currency_conversion() {
        Loan loan = Fixtures.stored(repository, true);
        Money usd = new Money(new BigDecimal("40.00"), Fixtures.USD);
        PaymentApplication result = service(rate("0.50")).handle(pay(loan, usd));
        assertThat(result.applied()).isEqualTo(Fixtures.eur("20.00"));
        assertThat(loan.outstanding()).isEqualTo(Fixtures.eur("80.00"));
        assertThat(publisher.published()).hasSize(1);
        assertThat(rateLookups).isEqualTo(1);
    }

    @Test
    @DisplayName("with no exchange rate the original mismatch is rethrown and nothing is saved or published")
    void no_rate() {
        Loan loan = Fixtures.stored(repository, true);
        repository.failOnSave(new IllegalStateException("save must not be called"));
        Money usd = new Money(new BigDecimal("40.00"), Fixtures.USD);
        assertThatThrownBy(() -> service(rate(null)).handle(pay(loan, usd)))
                .isInstanceOfSatisfying(CurrencyMismatch.class, e -> {
                    assertThat(e.expected()).isEqualTo(Fixtures.EUR);
                    assertThat(e.actual()).isEqualTo(Currency.getInstance("USD"));
                });
        assertThat(loan.outstanding()).isEqualTo(Fixtures.eur("100.00"));
        assertThat(publisher.published()).isEmpty();
    }
}
