package dev.architecturelearner.loanservicing.loan.bootstrap;

import com.tngtech.archunit.core.importer.ImportOption;
import com.tngtech.archunit.junit.AnalyzeClasses;
import com.tngtech.archunit.junit.ArchTest;
import com.tngtech.archunit.lang.ArchRule;

import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.noClasses;
import static com.tngtech.archunit.library.dependencies.SlicesRuleDefinition.slices;

/**
 * ADR-0012 rules 2 to 5 over every module. The test in loan-application cannot see the adapters; bootstrap
 * is the first module that has all of them on its classpath.
 */
@AnalyzeClasses(packages = "dev.architecturelearner.loanservicing", importOptions = ImportOption.DoNotIncludeTests.class)
class BootstrapArchitectureTest {

    @ArchTest
    static final ArchRule application_does_not_depend_on_adapters = noClasses()
            .that().resideInAPackage("..application..")
            .should().dependOnClassesThat().resideInAPackage("..adapter..");

    @ArchTest
    static final ArchRule adapters_do_not_depend_on_each_other = slices()
            .matching("..adapter.(*)..")
            .should().notDependOnEachOther();

    @ArchTest
    static final ArchRule no_spring_in_domain_or_application = noClasses()
            .that().resideInAnyPackage("..domain..", "..application..")
            .should().dependOnClassesThat().resideInAPackage("org.springframework..");

    @ArchTest
    static final ArchRule only_persistence_adapter_uses_spring_jdbc = noClasses()
            .that().resideOutsideOfPackage("..adapter.persistence..")
            .should().dependOnClassesThat().resideInAPackage("org.springframework.jdbc..");
}
