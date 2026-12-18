package dev.architecturelearner.loanservicing.payments.bootstrap.contract;

import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.cloud.contract.verifier.messaging.internal.ContractVerifierMessage;
import org.springframework.cloud.contract.verifier.messaging.internal.ContractVerifierMessaging;
import org.springframework.cloud.contract.verifier.messaging.internal.ContractVerifierObjectMapper;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Primary;

/** The beans the generated tests inject: the verifier on top of {@link CapturingMessaging}, which is the relay's sender. */
@TestConfiguration
public class ContractMessagingConfiguration {

    @Bean
    @Primary
    CapturingMessaging capturingMessaging() {
        return new CapturingMessaging();
    }

    @Bean
    ContractVerifierMessaging<ContractVerifierMessage> contractVerifierMessaging(CapturingMessaging messaging) {
        return new ContractVerifierMessaging<>(messaging, messaging) {
            @Override
            protected ContractVerifierMessage convert(ContractVerifierMessage message) {
                return message;
            }
        };
    }

    @Bean
    ContractVerifierObjectMapper contractVerifierObjectMapper(com.fasterxml.jackson.databind.ObjectMapper mapper) {
        return new ContractVerifierObjectMapper(mapper);
    }
}
