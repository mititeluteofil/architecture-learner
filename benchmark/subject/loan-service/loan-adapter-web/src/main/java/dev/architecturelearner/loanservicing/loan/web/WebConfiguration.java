package dev.architecturelearner.loanservicing.loan.web;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.web.idempotency.IdempotencyStore;
import dev.architecturelearner.loanservicing.loan.web.idempotency.IdempotentExecutor;
import org.springframework.beans.factory.ObjectProvider;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;

@Configuration(proxyBeanMethods = false)
public class WebConfiguration {

    @Bean
    LoanWebMapper loanWebMapper() {
        return new LoanWebMapper();
    }

    @Bean
    IdempotentExecutor idempotentExecutor(IdempotencyStore store, ObjectMapper mapper,
                                          ObjectProvider<IdempotentExecutor.TransactionWrapper> transaction) {
        return new IdempotentExecutor(store, mapper,
            transaction.getIfAvailable(() -> IdempotentExecutor.TransactionWrapper.NONE));
    }
}
