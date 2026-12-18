package dev.architecturelearner.loanservicing.loan.application.architecture;

import com.tngtech.archunit.core.importer.ImportOption;
import com.tngtech.archunit.junit.AnalyzeClasses;
import com.tngtech.archunit.junit.ArchTest;
import com.tngtech.archunit.lang.ArchRule;

import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.classes;
import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.noClasses;
import static com.tngtech.archunit.library.dependencies.SlicesRuleDefinition.slices;

/** The six rules of ADR-0012. Adapter rules pass vacuously until adapters exist (P4/P5). */
@AnalyzeClasses(packages = "dev.architecturelearner.loanservicing.loan", importOptions = ImportOption.DoNotIncludeTests.class)
class LoanArchitectureTest {

    @ArchTest
    static final ArchRule domain_depends_only_on_java_and_itself = classes()
        .that().resideInAPackage("..domain..")
        .should().onlyDependOnClassesThat().resideInAnyPackage("java..", "..domain..");

    @ArchTest
    static final ArchRule application_does_not_depend_on_adapters = noClasses()
        .that().resideInAPackage("..application..")
        .should().dependOnClassesThat().resideInAPackage("..adapter..")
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
}
