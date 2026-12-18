package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.in.RecordLoanEvent;
import org.apache.kafka.clients.admin.NewTopic;
import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.kafka.core.KafkaAdmin;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.kafka.listener.CommonErrorHandler;
import org.springframework.transaction.support.TransactionOperations;

import java.time.Duration;
import java.util.List;

@Configuration(proxyBeanMethods = false)
public class MessagingConfiguration {

    @Bean
    PaymentsEnvelopes paymentsEnvelopes(ObjectMapper mapper) {
        return new PaymentsEnvelopes(mapper);
    }

    @Bean
    OutboxRelay outboxRelay(OutboxSource source, KafkaTemplate<String, String> kafka) {
        return new OutboxRelay(source, kafka, Duration.ofSeconds(10));
    }

    @Bean
    LoanReplyListener loanReplyListener(HandleLoanReply handler, PaymentsInbox inbox,
                                        TransactionOperations transaction, ObjectMapper mapper) {
        return new LoanReplyListener(handler, inbox, transaction, mapper);
    }

    @Bean
    LoanEventListener loanEventListener(RecordLoanEvent handler, PaymentsInbox inbox,
                                        TransactionOperations transaction, ObjectMapper mapper) {
        return new LoanEventListener(handler, inbox, transaction, mapper);
    }

    /** Picked up by Spring Boot's listener container factory: retries, then the dead-letter topic. */
    @Bean
    CommonErrorHandler kafkaErrorHandler(KafkaTemplate<String, String> kafka) {
        return KafkaErrorHandling.errorHandler(kafka);
    }

    /** Only created where the relay runs, so an app without a broker does not try to reach one at start-up. */
    @Bean
    @ConditionalOnProperty(name = "payments.jobs.enabled", havingValue = "true", matchIfMissing = true)
    KafkaAdmin.NewTopics paymentsTopics() {
        List<NewTopic> topics = KafkaTopics.all();
        return new KafkaAdmin.NewTopics(topics.toArray(NewTopic[]::new));
    }
}
