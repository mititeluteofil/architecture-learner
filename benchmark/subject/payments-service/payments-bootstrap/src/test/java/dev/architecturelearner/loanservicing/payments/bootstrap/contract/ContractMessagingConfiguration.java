package dev.architecturelearner.loanservicing.payments.bootstrap.contract;

import com.fasterxml.jackson.databind.ObjectMapper;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.context.annotation.Bean;

/** The Kafka transport the contract verifier and the Stub Runner use in these tests. */
@TestConfiguration
public class ContractMessagingConfiguration {

    @Bean
    KafkaContractMessaging kafkaContractMessaging(@Value("${KAFKA_BOOTSTRAP_SERVERS}") String bootstrapServers,
                                                  ObjectMapper json) {
        return new KafkaContractMessaging(bootstrapServers, json);
    }
}
