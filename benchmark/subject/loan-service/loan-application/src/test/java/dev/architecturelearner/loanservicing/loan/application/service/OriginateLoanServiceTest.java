package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.application.testing.InMemoryLoanRepository;
import dev.architecturelearner.loanservicing.loan.application.testing.RecordingLoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanOriginated;
import dev.architecturelearner.loanservicing.loan.domain.model.Draft;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("OriginateLoanService")
class OriginateLoanServiceTest {

    InMemoryLoanRepository repository = new InMemoryLoanRepository();
    RecordingLoanEventPublisher publisher = new RecordingLoanEventPublisher();
    OriginateLoanService service;

    @BeforeEach
    void setUp() {
        service = new OriginateLoanService(repository, publisher);
    }

    @Test
    @DisplayName("originates, saves and publishes LoanOriginated")
    void happy_path() {
        Loan loan = service.handle(Fixtures.originateCommand());
        assertThat(loan.state()).isEqualTo(new Draft());
        assertThat(repository.findById(loan.id())).containsSame(loan);
        assertThat(publisher.published()).hasSize(1).first().isInstanceOf(LoanOriginated.class);
        assertThat(loan.pullEvents()).isEmpty();
    }

    @Test
    @DisplayName("a failed save publishes nothing")
    void failed_save() {
        repository.failOnSave(new IllegalStateException("db down"));
        OriginateLoan.Command command = Fixtures.originateCommand();
        assertThatThrownBy(() -> service.handle(command)).isInstanceOf(IllegalStateException.class);
        assertThat(publisher.published()).isEmpty();
    }
}
