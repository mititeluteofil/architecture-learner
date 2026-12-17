package dev.architecturelearner.loanservicing.payments.bootstrap.contract;

import com.fasterxml.jackson.databind.ObjectMapper;
import org.springframework.cloud.contract.spec.Contract;
import org.springframework.cloud.contract.verifier.util.ContractVerifierDslConverter;
import org.springframework.cloud.contract.verifier.util.MapConverter;

import java.io.File;
import java.nio.file.Path;
import java.util.Collection;
import java.util.Map;

/** Reads the shared contracts in {@code contracts/scc} the way a consumer does: the stub (client) side of a body. */
public final class ContractFiles {

    private static final Path ROOT = Path.of(System.getProperty("basedir", "."))
            .resolve("../../contracts/scc").toAbsolutePath().normalize();

    private ContractFiles() {}

    public static Contract load(String relativePath) {
        File file = ROOT.resolve(relativePath).toFile();
        Collection<Contract> contracts = ContractVerifierDslConverter.convertAsCollection(file.getParentFile(), file);
        return contracts.iterator().next();
    }

    /** The body of the contract's output message with every dynamic value replaced by its consumer-side example. */
    @SuppressWarnings("unchecked")
    public static Map<String, Object> outputBody(Contract contract) {
        Object client = contract.getOutputMessage().getBody().getClientValue();
        return (Map<String, Object>) MapConverter.getStubSideValues(client);
    }

    public static String outputJson(Contract contract) throws Exception {
        return new ObjectMapper().writeValueAsString(outputBody(contract));
    }

}
