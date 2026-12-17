package dev.architecturelearner.loanservicing.payments.architecture;

import com.tngtech.archunit.core.importer.ImportOption;
import com.tngtech.archunit.junit.AnalyzeClasses;
import com.tngtech.archunit.junit.ArchTest;
import com.tngtech.archunit.lang.ArchRule;

import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.classes;
import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.noClasses;
import static com.tngtech.archunit.library.dependencies.SlicesRuleDefinition.slices;

/**
 * The adapter rules of ADR-0012 on the whole of payments-service. The application module's architecture test
 * cannot see the adapters from its classpath, so they are checked here, where every module is present.
 */
@AnalyzeClasses(packages = "dev.architecturelearner.loanservicing.payments", importOptions = ImportOption.DoNotIncludeTests.class)
class BootstrapArchitectureTest {

    @ArchTest
    static final ArchRule only_persistence_adapter_uses_spring_jdbc = noClasses()
        .that().resideOutsideOfPackage("..adapter.persistence..")
        .should().dependOnClassesThat().resideInAPackage("org.springframework.jdbc..");

    /** Guards the rule above against passing vacuously: the adapter must actually be on this classpath. */
    @ArchTest
    static final ArchRule persistence_adapter_is_analysed = classes()
        .that().resideInAPackage("..adapter.persistence..").and().haveSimpleName("JdbcSagaRepository")
        .should().dependOnClassesThat().resideInAPackage("org.springframework.jdbc..");

    @ArchTest
    static final ArchRule only_messaging_adapter_uses_kafka = noClasses()
        .that().resideOutsideOfPackage("..adapter.messaging..")
        .and().resideOutsideOfPackage("..bootstrap..")
        .should().dependOnClassesThat().resideInAPackage("org.springframework.kafka..");

    @ArchTest
    static final ArchRule adapters_do_not_depend_on_each_other = slices()
        .matching("..adapter.(*)..")
        .should().notDependOnEachOther();

    @ArchTest
    static final ArchRule application_does_not_depend_on_adapters = noClasses()
        .that().resideInAPackage("..application..")
        .should().dependOnClassesThat().resideInAnyPackage("..adapter..", "..web..", "..bootstrap..");

    @ArchTest
    static final ArchRule web_adapter_does_not_use_the_other_adapters = noClasses()
        .that().resideInAPackage("..payments.web..")
        .should().dependOnClassesThat().resideInAnyPackage("..adapter.persistence..", "..adapter.messaging..");

    @ArchTest
    static final ArchRule payments_service_never_touches_loan_service_code = noClasses()
        .that().resideInAPackage("dev.architecturelearner.loanservicing.payments..")
        .should().dependOnClassesThat().resideInAPackage("dev.architecturelearner.loanservicing.loan..");
}
