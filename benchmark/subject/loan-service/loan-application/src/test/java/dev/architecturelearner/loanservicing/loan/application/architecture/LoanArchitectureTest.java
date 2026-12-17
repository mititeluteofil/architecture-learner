package dev.architecturelearner.loanservicing.loan.application.architecture;

import com.tngtech.archunit.base.DescribedPredicate;
import com.tngtech.archunit.core.domain.JavaClass;
import com.tngtech.archunit.core.domain.JavaMethod;
import com.tngtech.archunit.lang.ArchCondition;
import com.tngtech.archunit.lang.ArchRule;
import com.tngtech.archunit.lang.ConditionEvents;
import com.tngtech.archunit.lang.SimpleConditionEvent;
import com.tngtech.archunit.junit.AnalyzeClasses;
import com.tngtech.archunit.junit.ArchTest;

import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.classes;
import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.noClasses;
import static com.tngtech.archunit.lang.syntax.ArchRuleDefinition.noMethods;
import static com.tngtech.archunit.library.dependencies.SlicesRuleDefinition.slices;

/** The six rules of ADR-0012, plus "ports have no default methods" (ADR-0010). */
@AnalyzeClasses(packages = "dev.architecturelearner.loanservicing.loan")
class LoanArchitectureTest {

    private static final String[] PORTS = {"..port.in..", "..port.out.."};

    /** Nested command records live in the port package but are not ports themselves. */
    private static final DescribedPredicate<JavaClass> TOP_LEVEL = new DescribedPredicate<>("top-level") {
        @Override
        public boolean test(JavaClass input) {
            return input.getEnclosingClass().isEmpty();
        }
    };

    @ArchTest
    static final ArchRule domainDependsOnlyOnJavaAndItself = classes().that().resideInAPackage("..domain..")
            .should().onlyDependOnClassesThat().resideInAnyPackage("java..", "..domain..");

    @ArchTest
    static final ArchRule applicationDoesNotDependOnAdapters = noClasses().that().resideInAPackage("..application..")
            .should().dependOnClassesThat().resideInAPackage("..adapter..");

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
    static final ArchRule portsAreInterfaces = classes()
            .that().resideInAnyPackage(PORTS).and(TOP_LEVEL)
            .should().beInterfaces();

    @ArchTest
    static final ArchRule portsLiveInPortPackages = classes()
            .that().haveSimpleNameEndingWith("Repository").or().haveSimpleNameEndingWith("Publisher")
            .and().resideInAPackage("..application..").and().areInterfaces()
            .should().resideInAnyPackage(PORTS);

    @ArchTest
    static final ArchRule portsHaveNoDefaultMethods = noMethods()
            .that().areDeclaredInClassesThat().resideInAnyPackage(PORTS)
            .should(beDefault());

    private static ArchCondition<JavaMethod> beDefault() {
        return new ArchCondition<>("be default methods") {
            @Override
            public void check(JavaMethod method, ConditionEvents events) {
                boolean isDefault = method.reflect().isDefault();
                events.add(new SimpleConditionEvent(method, isDefault, method.getFullName()
                        + (isDefault ? " is a default method" : " is not a default method")));
            }
        };
    }
}
