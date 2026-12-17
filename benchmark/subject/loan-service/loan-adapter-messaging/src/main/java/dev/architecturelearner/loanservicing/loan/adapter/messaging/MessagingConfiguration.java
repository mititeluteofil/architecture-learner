package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import org.apache.kafka.clients.admin.NewTopic;
import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.kafka.core.KafkaAdmin;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.kafka.listener.CommonErrorHandler;
import org.springframework.transaction.support.TransactionOperations;

import java.time.Clock;
import java.time.Duration;
import java.util.List;

@Configuration(proxyBeanMethods = false)
public class MessagingConfiguration {

    @Bean
    EventEnvelopeSerializer eventEnvelopeSerializer(ObjectMapper mapper) {
        return new EventEnvelopeSerializer(mapper);
    }

    @Bean
    OutboxRelay outboxRelay(OutboxSource source, EventEnvelopeSerializer envelopes,
                            KafkaTemplate<String, String> kafka) {
        return new OutboxRelay(source, envelopes, kafka, Duration.ofSeconds(10));
    }

    @Bean
    OutboxJanitor outboxJanitor(OutboxSource source, Clock clock) {
        return new OutboxJanitor(source, clock);
    }

    @Bean
    LoanCommandListener loanCommandListener(ApplyPayment applyPayment, CommandInbox inbox, ReplyOutbox replyOutbox,
                                            TransactionOperations transaction, ObjectMapper mapper, Clock clock) {
        return new LoanCommandListener(applyPayment, inbox, replyOutbox, transaction, mapper, clock);
    }

    /** Picked up by Spring Boot's listener container factory: retries, then the dead-letter topic. */
    @Bean
    CommonErrorHandler kafkaErrorHandler(KafkaTemplate<String, String> kafka) {
        return KafkaErrorHandling.errorHandler(kafka);
    }

    /** Only created where the relay runs, so an app without a broker does not try to reach one at start-up. */
    @Bean
    @ConditionalOnProperty(name = "loan.outbox.relay.enabled", havingValue = "true", matchIfMissing = true)
    KafkaAdmin.NewTopics loanTopics() {
        List<NewTopic> topics = KafkaTopics.all();
        return new KafkaAdmin.NewTopics(topics.toArray(NewTopic[]::new));
    }
}
