package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.application.testing.InMemoryLoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanActivated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanClosed;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanCured;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanDelinquent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanOriginated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanPaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.event.PaymentApplied;
import dev.architecturelearner.loanservicing.loan.domain.model.Active;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.Closed;
import dev.architecturelearner.loanservicing.loan.domain.model.Delinquent;
import dev.architecturelearner.loanservicing.loan.domain.model.Draft;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.PaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.util.List;
import java.util.Optional;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class LoanUseCasesTest extends UseCaseTest {

    @Test
    void originateSavesDraftAndPublishesEvent() {
        Loan loan = originate().execute(new OriginateLoan.Command(new BorrowerId(UUID.randomUUID()), eur("500"),
                InterestRate.ofPercent("5"), new Term(6), START));
        assertThat(repository.findById(loan.id())).get().extracting(Loan::state).isEqualTo(new Draft());
        assertThat(loan.schedule().installments()).hasSize(6);
        assertThat(publisher.published()).singleElement().isInstanceOf(LoanOriginated.class);
    }

    @Test
    void activateUsesTheClockDate() {
        LoanId id = originated();
        activate().execute(new ActivateLoan.Command(id));
        assertThat(get().execute(new GetLoan.Command(id)).state()).isEqualTo(new Active(START));
        assertThat(publisher.published()).extracting(Object::getClass)
                .containsExactly(LoanOriginated.class, LoanActivated.class);
    }

    @Test
    void activateTwiceIsIllegalAndPublishesNothingMore() {
        LoanId id = activated();
        int before = publisher.published().size();
        assertThatThrownBy(() -> activate().execute(new ActivateLoan.Command(id))).isInstanceOf(IllegalTransition.class);
        assertThat(publisher.published()).hasSize(before);
    }

    @Test
    void applyPaymentSavesAndPublishesInOrder() {
        LoanId id = activated();
        PaymentApplication result = applyPayment().execute(payment(id, eur("400.00")));
        assertThat(result.applied()).isEqualTo(eur("400.00"));
        assertThat(get().execute(new GetLoan.Command(id)).outstanding()).isEqualTo(eur("616.70"));
        assertThat(publisher.published()).extracting(Object::getClass)
                .containsExactly(LoanOriginated.class, LoanActivated.class, PaymentApplied.class);
    }

    @Test
    void fullPaymentReturnsExcessAndPublishesPaidInFull() {
        LoanId id = activated();
        Loan loan = get().execute(new GetLoan.Command(id));
        var amount = loan.schedule().totalOutstanding().plus(eur("3.00"));
        PaymentApplication result = applyPayment().execute(payment(id, amount));
        assertThat(result.excess()).isEqualTo(eur("3.00"));
        assertThat(get().execute(new GetLoan.Command(id)).state()).isEqualTo(new PaidInFull(START));
        assertThat(publisher.published()).last().isInstanceOf(LoanPaidInFull.class);
    }

    @Test
    void foreignCurrencyPaymentIsConvertedAndRetried() {
        LoanId id = activated();
        usdRates.put(USD, new BigDecimal("0.9255"));
        PaymentApplication result = applyPayment().execute(payment(id, usd("10.00")));
        assertThat(result.applied()).isEqualTo(eur("9.26"));
        assertThat(get().execute(new GetLoan.Command(id)).schedule().totalOutstanding())
                .isEqualTo(eur("1020.07").minus(eur("9.26")));
    }

    @Test
    void foreignCurrencyWithoutRateRethrowsAndSavesNothing() {
        LoanId id = activated();
        int before = publisher.published().size();
        assertThatThrownBy(() -> applyPayment().execute(payment(id, usd("10.00"))))
                .isInstanceOf(CurrencyMismatch.class);
        assertThat(publisher.published()).hasSize(before);
        assertThat(get().execute(new GetLoan.Command(id)).outstanding()).isEqualTo(eur("1000.00"));
    }

    @Test
    void evaluateDelinquencyMarksAndCures() {
        LoanId id = activated();
        clock.setToday(START.plusDays(30));
        Loan loan = evaluate().execute(new EvaluateDelinquency.Command(id));
        assertThat(loan.state()).isEqualTo(new Delinquent(START.plusDays(30), 30));

        applyPayment().execute(payment(id, eur("340.02")));
        loan = evaluate().execute(new EvaluateDelinquency.Command(id));
        assertThat(loan.state()).isEqualTo(new Active(START.plusDays(30)));
        assertThat(publisher.published()).extracting(Object::getClass).containsExactly(
                LoanOriginated.class, LoanActivated.class, LoanDelinquent.class, PaymentApplied.class,
                LoanCured.class);
    }

    @Test
    void evaluateDelinquencyBeforeThresholdChangesNothing() {
        LoanId id = activated();
        clock.setToday(START.plusDays(29));
        Loan loan = evaluate().execute(new EvaluateDelinquency.Command(id));
        assertThat(loan.state()).isEqualTo(new Active(START));
        assertThat(publisher.published()).hasSize(2);
    }

    @Test
    void closeRequiresPaidInFull() {
        LoanId id = activated();
        assertThatThrownBy(() -> close().execute(new CloseLoan.Command(id))).isInstanceOf(IllegalTransition.class);
        Loan loan = get().execute(new GetLoan.Command(id));
        applyPayment().execute(payment(id, loan.schedule().totalOutstanding()));
        Loan closed = close().execute(new CloseLoan.Command(id));
        assertThat(closed.state()).isEqualTo(new Closed(START));
        assertThat(publisher.published()).last().isInstanceOf(LoanClosed.class);
    }

    @Test
    void unknownLoanIsNotFoundForEveryUseCase() {
        LoanId id = LoanId.newId();
        assertThatThrownBy(() -> get().execute(new GetLoan.Command(id))).isInstanceOf(LoanNotFound.class);
        assertThatThrownBy(() -> activate().execute(new ActivateLoan.Command(id))).isInstanceOf(LoanNotFound.class);
        assertThatThrownBy(() -> applyPayment().execute(payment(id, eur("1")))).isInstanceOf(LoanNotFound.class);
        assertThatThrownBy(() -> evaluate().execute(new EvaluateDelinquency.Command(id))).isInstanceOf(LoanNotFound.class);
        assertThatThrownBy(() -> close().execute(new CloseLoan.Command(id))).isInstanceOf(LoanNotFound.class);
        assertThat(publisher.published()).isEmpty();
    }

    @Test
    void nothingIsPublishedWhenSaveFails() {
        LoanId id = activated();
        int before = publisher.published().size();
        LoanRepository failing = new LoanRepository() {
            @Override
            public Optional<Loan> findById(LoanId loanId) {
                return repository.findById(loanId);
            }

            @Override
            public void save(Loan loan) {
                throw new IllegalStateException("db down");
            }
        };
        assertThatThrownBy(() -> new ApplyPaymentService(failing, publisher, rates, clock)
                .execute(payment(id, eur("10"))))
                .isInstanceOf(IllegalStateException.class);
        assertThatThrownBy(() -> new OriginateLoanService(failing, publisher)
                .execute(new OriginateLoan.Command(new BorrowerId(UUID.randomUUID()), eur("5"),
                        InterestRate.ofPercent("1"), new Term(1), START)))
                .isInstanceOf(IllegalStateException.class);
        assertThat(publisher.published()).hasSize(before);
    }

    @Test
    void saveHappensBeforePublish() {
        InMemoryLoanRepository repo = new InMemoryLoanRepository();
        LoanEventPublisher checking = (List<LoanEvent> events) ->
                assertThat(repo.size()).as("saved before publishing").isEqualTo(1);
        new OriginateLoanService(repo, checking).execute(new OriginateLoan.Command(
                new BorrowerId(UUID.randomUUID()), eur("5"), InterestRate.ofPercent("1"), new Term(1), START));
    }

    @Test
    void inMemoryRepositoryStoresCopies() {
        LoanId id = originated();
        Loan loaded = repository.findById(id).orElseThrow();
        loaded.activate(START); // never saved
        assertThat(repository.findById(id).orElseThrow().state()).isEqualTo(new Draft());
    }
}
