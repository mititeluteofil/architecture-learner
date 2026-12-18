package dev.architecturelearner.loanservicing.payments.bootstrap;

import com.tngtech.archunit.junit.AnalyzeClasses;
import com.tngtech.archunit.junit.ArchTest;
import com.tngtech.archunit.lang.ArchRule;

import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.classes;
import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.noClasses;
import static com.tngtech.archunit.library.dependencies.SlicesRuleDefinition.slices;

/**
 * The ADR-0012 rules over every payments module at once, plus ADR-0022: payments-service never depends on loan code,
 * so the only coupling between the two services is the contracts.
 */
@AnalyzeClasses(packages = "dev.architecturelearner.loanservicing.payments")
class PaymentsServiceArchitectureTest {

    @ArchTest
    static final ArchRule domainDependsOnlyOnJavaAndItself = classes().that().resideInAPackage("..domain..")
            .should().onlyDependOnClassesThat().resideInAnyPackage("java..", "..domain..");

    @ArchTest
    static final ArchRule applicationDoesNotDependOnAdapters = noClasses().that().resideInAPackage("..application..")
            .should().dependOnClassesThat().resideInAnyPackage("..adapter..", "..bootstrap..");

    @ArchTest
    static final ArchRule adaptersDoNotDependOnEachOther = slices().matching("..adapter.(*)..")
            .should().notDependOnEachOther();

    @ArchTest
    static final ArchRule noSpringInDomainOrApplication = noClasses()
            .that().resideInAnyPackage("..domain..", "..application..")
            .should().dependOnClassesThat().resideInAPackage("org.springframework..");

    @ArchTest
    static final ArchRule onlyPersistenceAdapterUsesSpringJdbc = noClasses()
            .that().resideOutsideOfPackage("..adapter.persistence..")
            .should().dependOnClassesThat().resideInAPackage("org.springframework.jdbc..");

    @ArchTest
    static final ArchRule onlyMessagingAdapterUsesKafka = noClasses()
            .that().resideOutsideOfPackage("..adapter.messaging..")
            .should().dependOnClassesThat().resideInAPackage("org.springframework.kafka..");

    @ArchTest
    static final ArchRule portsAreInterfaces = classes()
            .that().resideInAnyPackage("..port.in..", "..port.out..").and().areTopLevelClasses()
            .should().beInterfaces();

    @ArchTest
    static final ArchRule adaptersDoNotUseTheServicesDirectly = noClasses().that().resideInAPackage("..adapter..")
            .should().dependOnClassesThat().resideInAPackage("..application.service..");

    @ArchTest
    static final ArchRule paymentsNeverUsesLoanCode = noClasses().that().resideInAPackage("..payments..")
            .should().dependOnClassesThat().resideInAPackage("dev.architecturelearner.loanservicing.loan..");
}
