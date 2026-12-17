package dev.architecturelearner.loanservicing.payments.bootstrap;

import org.junit.jupiter.api.Test;
import org.springframework.boot.WebApplicationType;
import org.springframework.boot.builder.SpringApplicationBuilder;
import org.springframework.boot.env.YamlPropertySourceLoader;
import org.springframework.context.ConfigurableApplicationContext;
import org.springframework.core.io.ClassPathResource;
import org.springframework.web.client.RestClient;

import java.net.ServerSocket;

import static org.assertj.core.api.Assertions.assertThat;

/** infra/CONTRACT.md: {@code PORT} sets the port; {@code /health/live} and {@code /health/ready} return 200. */
class RuntimeContractTest {

    private static int freePort() throws Exception {
        try (ServerSocket socket = new ServerSocket(0)) {
            return socket.getLocalPort();
        }
    }

    @Test
    void portEnvironmentVariableSetsThePortAndBothHealthUrlsAnswer200() throws Exception {
        int port = freePort();
        // "PORT" is read as a property here because a test cannot set a process environment variable.
        try (ConfigurableApplicationContext context = new SpringApplicationBuilder(PaymentsServiceApplication.class)
                .web(WebApplicationType.SERVLET)
                .properties("spring.config.name=" + PaymentsServiceApplication.CONFIG_NAME, "PORT=" + port)
                .run()) {
            RestClient client = RestClient.create("http://localhost:" + port);

            for (String path : new String[]{"/health/live", "/health/ready"}) {
                var response = client.get().uri(path).retrieve().toEntity(String.class);
                assertThat(response.getStatusCode().value()).as(path).isEqualTo(200);
                assertThat(response.getBody()).as(path).contains("\"status\":\"UP\"");
            }
        }
    }

    @Test
    void paymentsYmlReadsThePortFromPortWithDefault8080() throws Exception {
        var sources = new YamlPropertySourceLoader().load("payments", new ClassPathResource("payments.yml"));
        assertThat(sources.get(0).getProperty("server.port")).isEqualTo("${PORT:8080}");
        assertThat(sources.get(0).getProperty("spring.application.name")).isEqualTo("payments-service");
    }
}
