package dev.architecturelearner.loanservicing.payments.bootstrap;

import org.springframework.boot.SpringApplication;
import org.springframework.boot.autoconfigure.SpringBootApplication;

import java.util.Map;

@SpringBootApplication(scanBasePackages = {
        "dev.architecturelearner.loanservicing.payments.bootstrap",
        "dev.architecturelearner.loanservicing.payments.adapter.web",
        "dev.architecturelearner.loanservicing.payments.adapter.persistence",
        "dev.architecturelearner.loanservicing.payments.adapter.messaging"
})
public class PaymentsServiceApplication {

    /**
     * Payments reads {@code payments.yml}, not {@code application.yml}: the system test runs this service and
     * loan-service in one JVM, and two {@code application.yml} files on one classpath would collide.
     */
    public static final String CONFIG_NAME = "payments";

    public static void main(String[] args) {
        SpringApplication application = new SpringApplication(PaymentsServiceApplication.class);
        application.setDefaultProperties(Map.of("spring.config.name", CONFIG_NAME));
        application.run(args);
    }
}
