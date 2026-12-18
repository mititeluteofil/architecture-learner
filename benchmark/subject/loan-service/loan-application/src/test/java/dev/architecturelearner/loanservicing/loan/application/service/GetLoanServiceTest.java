package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.testing.InMemoryLoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("GetLoanService")
class GetLoanServiceTest {

    InMemoryLoanRepository repository = new InMemoryLoanRepository();
    GetLoanService service = new GetLoanService(repository);

    @Test
    @DisplayName("returns the stored loan")
    void happy_path() {
        Loan loan = Fixtures.stored(repository, false);
        assertThat(service.handle(new GetLoan.Command(loan.id()))).isSameAs(loan);
    }

    @Test
    @DisplayName("unknown loan is not found")
    void not_found() {
        assertThatThrownBy(() -> service.handle(new GetLoan.Command(LoanId.newId())))
                .isInstanceOf(LoanNotFound.class);
    }
}
