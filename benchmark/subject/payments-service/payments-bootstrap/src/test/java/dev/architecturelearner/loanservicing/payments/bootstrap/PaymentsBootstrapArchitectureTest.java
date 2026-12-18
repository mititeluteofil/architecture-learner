package dev.architecturelearner.loanservicing.payments.bootstrap;

import com.tngtech.archunit.core.importer.ImportOption;
import com.tngtech.archunit.junit.AnalyzeClasses;
import com.tngtech.archunit.junit.ArchTest;
import com.tngtech.archunit.lang.ArchRule;

import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.noClasses;
import static com.tngtech.archunit.library.dependencies.SlicesRuleDefinition.slices;

/**
 * ADR-0012 rules 2 to 5 over every payments module, plus the context boundary of ADR-0022 in both directions.
 * Loan-service's classes are on this module's test classpath, which is what lets the reverse rule see them.
 */
@AnalyzeClasses(packages = "dev.architecturelearner.loanservicing", importOptions = ImportOption.DoNotIncludeTests.class)
class PaymentsBootstrapArchitectureTest {

    @ArchTest
    static final ArchRule application_does_not_depend_on_adapters = noClasses()
            .that().resideInAPackage("..application..")
            .should().dependOnClassesThat().resideInAPackage("..adapter..");

    @ArchTest
    static final ArchRule payments_adapters_do_not_depend_on_each_other = slices()
            .matching("..payments.adapter.(*)..")
            .should().notDependOnEachOther();

    @ArchTest
    static final ArchRule no_spring_in_domain_or_application = noClasses()
            .that().resideInAnyPackage("..domain..", "..application..")
            .should().dependOnClassesThat().resideInAPackage("org.springframework..");

    @ArchTest
    static final ArchRule only_persistence_adapter_uses_spring_jdbc = noClasses()
            .that().resideInAPackage("..payments..").and().resideOutsideOfPackage("..adapter.persistence..")
            .should().dependOnClassesThat().resideInAPackage("org.springframework.jdbc..");

    @ArchTest
    static final ArchRule payments_never_depends_on_loan = noClasses()
            .that().resideInAPackage("dev.architecturelearner.loanservicing.payments..")
            .should().dependOnClassesThat().resideInAPackage("dev.architecturelearner.loanservicing.loan..");

    @ArchTest
    static final ArchRule loan_never_depends_on_payments = noClasses()
            .that().resideInAPackage("dev.architecturelearner.loanservicing.loan..")
            .should().dependOnClassesThat().resideInAPackage("dev.architecturelearner.loanservicing.payments..");
}
