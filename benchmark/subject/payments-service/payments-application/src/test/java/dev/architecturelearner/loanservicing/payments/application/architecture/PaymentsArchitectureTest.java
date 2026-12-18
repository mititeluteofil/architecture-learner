package dev.architecturelearner.loanservicing.payments.application.architecture;

import com.tngtech.archunit.core.importer.ImportOption;
import com.tngtech.archunit.junit.AnalyzeClasses;
import com.tngtech.archunit.junit.ArchTest;
import com.tngtech.archunit.lang.ArchRule;

import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.classes;
import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.noClasses;
import static com.tngtech.archunit.library.dependencies.SlicesRuleDefinition.slices;

/** The hexagon rules of ADR-0012 for payments-service. Adapter rules are checked on the whole app in bootstrap. */
@AnalyzeClasses(packages = "dev.architecturelearner.loanservicing.payments", importOptions = ImportOption.DoNotIncludeTests.class)
class PaymentsArchitectureTest {

    @ArchTest
    static final ArchRule domain_depends_only_on_java_and_itself = classes()
        .that().resideInAPackage("..domain..")
        .should().onlyDependOnClassesThat().resideInAnyPackage("java..", "..domain..");

    @ArchTest
    static final ArchRule application_depends_only_on_java_domain_and_itself = classes()
        .that().resideInAPackage("..application..")
        .should().onlyDependOnClassesThat().resideInAnyPackage("java..", "..domain..", "..application..");

    @ArchTest
    static final ArchRule application_does_not_depend_on_adapters = noClasses()
        .that().resideInAPackage("..application..")
        .should().dependOnClassesThat().resideInAnyPackage("..adapter..", "..web..", "..bootstrap..")
        .allowEmptyShould(true);

    @ArchTest
    static final ArchRule adapters_do_not_depend_on_each_other = slices()
        .matching("..adapter.(*)..")
        .should().notDependOnEachOther()
        .allowEmptyShould(true);

    @ArchTest
    static final ArchRule no_spring_in_domain_or_application = noClasses()
        .that().resideInAnyPackage("..domain..", "..application..")
        .should().dependOnClassesThat().resideInAPackage("org.springframework..");

    @ArchTest
    static final ArchRule only_persistence_adapter_uses_spring_jdbc = noClasses()
        .that().resideOutsideOfPackage("..adapter.persistence..")
        .should().dependOnClassesThat().resideInAPackage("org.springframework.jdbc..")
        .allowEmptyShould(true);

    @ArchTest
    static final ArchRule ports_are_interfaces = classes()
        .that().resideInAnyPackage("..port.in", "..port.out").and().areTopLevelClasses()
        .should().beInterfaces();

    @ArchTest
    static final ArchRule payments_never_reaches_into_loan_service = noClasses()
        .that().resideInAPackage("dev.architecturelearner.loanservicing.payments..")
        .should().dependOnClassesThat().resideInAPackage("dev.architecturelearner.loanservicing.loan..");
}
