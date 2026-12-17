package dev.architecturelearner.loanservicing.loan.architecture;

import com.tngtech.archunit.core.importer.ImportOption;
import com.tngtech.archunit.junit.AnalyzeClasses;
import com.tngtech.archunit.junit.ArchTest;
import com.tngtech.archunit.lang.ArchRule;

import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.classes;
import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.noClasses;
import static com.tngtech.archunit.library.dependencies.SlicesRuleDefinition.slices;

/**
 * The adapter rules of ADR-0012 on the whole application. loan-application's own architecture test can't see
 * the adapters from its classpath, so these are checked here, where every module is present.
 */
@AnalyzeClasses(packages = "dev.architecturelearner.loanservicing.loan", importOptions = ImportOption.DoNotIncludeTests.class)
class BootstrapArchitectureTest {

    @ArchTest
    static final ArchRule only_persistence_adapter_uses_spring_jdbc = noClasses()
        .that().resideOutsideOfPackage("..adapter.persistence..")
        .should().dependOnClassesThat().resideInAPackage("org.springframework.jdbc..");

    /** Guards the rule above against passing vacuously: the adapter must actually be on this classpath. */
    @ArchTest
    static final ArchRule persistence_adapter_is_analysed = classes()
        .that().resideInAPackage("..adapter.persistence..").and().haveSimpleName("JdbcLoanRepository")
        .should().dependOnClassesThat().resideInAPackage("org.springframework.jdbc..");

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
        .that().resideInAPackage("..loan.web..")
        .should().dependOnClassesThat().resideInAnyPackage("..adapter.persistence..", "..adapter.messaging..");
}
