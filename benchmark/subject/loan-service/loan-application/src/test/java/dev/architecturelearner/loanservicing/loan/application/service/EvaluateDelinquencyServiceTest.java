package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.application.testing.FixedClock;
import dev.architecturelearner.loanservicing.loan.application.testing.InMemoryLoanRepository;
import dev.architecturelearner.loanservicing.loan.application.testing.RecordingLoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanDelinquent;
import dev.architecturelearner.loanservicing.loan.domain.model.Active;
import dev.architecturelearner.loanservicing.loan.domain.model.Delinquent;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.time.LocalDate;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("EvaluateDelinquencyService")
class EvaluateDelinquencyServiceTest {

    static final LocalDate LATE = Fixtures.FIRST_DUE.plusDays(30);

    InMemoryLoanRepository repository = new InMemoryLoanRepository();
    RecordingLoanEventPublisher publisher = new RecordingLoanEventPublisher();

    EvaluateDelinquencyService serviceAt(LocalDate today) {
        return new EvaluateDelinquencyService(repository, publisher, FixedClock.at(today),
                DelinquencyPolicy.standard());
    }

    @Test
    @DisplayName("marks a loan 30 days past due as delinquent, saves and publishes")
    void happy_path() {
        Loan loan = Fixtures.stored(repository, true);
        Loan result = serviceAt(LATE).handle(new EvaluateDelinquency.Command(loan.id()));
        assertThat(result.state()).isEqualTo(new Delinquent(LATE, 30));
        assertThat(publisher.published()).containsExactly(new LoanDelinquent(loan.id(), 30, LATE));
    }

    @Test
    @DisplayName("leaves a loan under the threshold alone and publishes nothing")
    void under_threshold() {
        Loan loan = Fixtures.stored(repository, true);
        serviceAt(LATE.minusDays(1)).handle(new EvaluateDelinquency.Command(loan.id()));
        assertThat(loan.state()).isEqualTo(new Active(Fixtures.TODAY));
        assertThat(publisher.published()).isEmpty();
    }

    @Test
    @DisplayName("unknown loan is not found")
    void not_found() {
        assertThatThrownBy(() -> serviceAt(LATE).handle(new EvaluateDelinquency.Command(LoanId.newId())))
                .isInstanceOf(LoanNotFound.class);
    }

    @Test
    @DisplayName("a failed save publishes nothing")
    void failed_save() {
        Loan loan = Fixtures.stored(repository, true);
        repository.failOnSave(new IllegalStateException("db down"));
        assertThatThrownBy(() -> serviceAt(LATE).handle(new EvaluateDelinquency.Command(loan.id())))
                .isInstanceOf(IllegalStateException.class);
        assertThat(publisher.published()).isEmpty();
    }
}
