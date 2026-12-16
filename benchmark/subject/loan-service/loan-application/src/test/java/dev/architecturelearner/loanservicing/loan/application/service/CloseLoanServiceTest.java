package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.testing.FixedClock;
import dev.architecturelearner.loanservicing.loan.application.testing.InMemoryLoanRepository;
import dev.architecturelearner.loanservicing.loan.application.testing.RecordingLoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanClosed;
import dev.architecturelearner.loanservicing.loan.domain.model.Active;
import dev.architecturelearner.loanservicing.loan.domain.model.Closed;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("CloseLoanService")
class CloseLoanServiceTest {

    InMemoryLoanRepository repository = new InMemoryLoanRepository();
    RecordingLoanEventPublisher publisher = new RecordingLoanEventPublisher();
    CloseLoanService service;

    @BeforeEach
    void setUp() {
        service = new CloseLoanService(repository, publisher, FixedClock.at(Fixtures.TODAY));
    }

    private Loan paidInFull() {
        Loan loan = Fixtures.stored(repository, true);
        loan.applyPayment(new PaymentId(UUID.randomUUID()), Fixtures.eur("100.00"), Fixtures.TODAY);
        loan.pullEvents();
        return loan;
    }

    @Test
    @DisplayName("happy path: changes the loan, saves it and publishes the event")
    void happy_path() {
        Loan loan = paidInFull();
        Loan result = service.handle(new CloseLoan.Command(loan.id()));
        assertThat(result.state()).isEqualTo(new Closed(Fixtures.TODAY));
        assertThat(repository.findById(loan.id())).containsSame(loan);
        assertThat(publisher.published()).containsExactly(new LoanClosed(loan.id(), Fixtures.TODAY));
    }

    @Test
    @DisplayName("unknown loan is not found")
    void not_found() {
        LoanId unknown = LoanId.newId();
        assertThatThrownBy(() -> service.handle(new CloseLoan.Command(unknown)))
                .isInstanceOf(LoanNotFound.class);
        assertThat(publisher.published()).isEmpty();
    }

    @Test
    @DisplayName("a rejected command publishes nothing")
    void rejected() {
        Loan loan = Fixtures.stored(repository, true);
        assertThatThrownBy(() -> service.handle(new CloseLoan.Command(loan.id())))
                .isInstanceOf(IllegalTransition.class);
        assertThat(publisher.published()).isEmpty();
    }

    @Test
    @DisplayName("a failed save publishes nothing")
    void failed_save() {
        Loan loan = paidInFull();
        repository.failOnSave(new IllegalStateException("db down"));
        assertThatThrownBy(() -> service.handle(new CloseLoan.Command(loan.id())))
                .isInstanceOf(IllegalStateException.class);
        assertThat(publisher.published()).isEmpty();
    }
}
