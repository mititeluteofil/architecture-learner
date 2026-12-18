package dev.architecturelearner.loanservicing.loan.bootstrap;

import org.springframework.boot.SpringApplication;
import org.springframework.boot.autoconfigure.SpringBootApplication;

@SpringBootApplication(scanBasePackages = {
        "dev.architecturelearner.loanservicing.loan.bootstrap",
        "dev.architecturelearner.loanservicing.loan.adapter.web",
        "dev.architecturelearner.loanservicing.loan.adapter.persistence",
        "dev.architecturelearner.loanservicing.loan.adapter.messaging"
})
public class LoanServiceApplication {

    public static void main(String[] args) {
        SpringApplication.run(LoanServiceApplication.class, args);
    }
}
