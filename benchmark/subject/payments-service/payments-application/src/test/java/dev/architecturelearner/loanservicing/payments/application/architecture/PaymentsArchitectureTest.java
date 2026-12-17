package dev.architecturelearner.loanservicing.payments.application.architecture;

import com.tngtech.archunit.junit.AnalyzeClasses;
import com.tngtech.archunit.junit.ArchTest;
import com.tngtech.archunit.lang.ArchRule;

import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.classes;
import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.noClasses;

/** The ADR-0012 rules that this module can see: it has the domain and the application layer, not the adapters. */
@AnalyzeClasses(packages = "dev.architecturelearner.loanservicing.payments")
class PaymentsArchitectureTest {

    @ArchTest
    static final ArchRule domainDependsOnlyOnJavaAndItself = classes().that().resideInAPackage("..domain..")
            .should().onlyDependOnClassesThat().resideInAnyPackage("java..", "..domain..");

    @ArchTest
    static final ArchRule applicationDoesNotDependOnAdapters = noClasses().that().resideInAPackage("..application..")
            .should().dependOnClassesThat().resideInAnyPackage("..adapter..", "..bootstrap..");

    @ArchTest
    static final ArchRule noSpringInDomainOrApplication = noClasses()
            .that().resideInAnyPackage("..domain..", "..application..")
            .should().dependOnClassesThat().resideInAPackage("org.springframework..");

    @ArchTest
    static final ArchRule portsAreInterfaces = classes()
            .that().resideInAnyPackage("..port.in..", "..port.out..").and().areTopLevelClasses()
            .should().beInterfaces();

    @ArchTest
    static final ArchRule paymentsNeverUsesLoanCode = noClasses().that().resideInAPackage("..payments..")
            .should().dependOnClassesThat().resideInAPackage("dev.architecturelearner.loanservicing.loan..");
}
