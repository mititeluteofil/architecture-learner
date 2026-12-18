---
title: "P3 port design choices: TimeProvider, closed events, Property test name, decimal"
author: Bench
date: 2026-12-18
branch: master
id: l-7eae6dc0
scope: repo
status: active
src: agent
touches:
  - Directory.Packages.props
  - LoanServicing.slnx
  - loan-service/src/LoanServicing.Loans.Domain/LoanServicing.Loans.Domain.csproj
  - loan-service/src/LoanServicing.Loans.Domain/Model/Loan.cs
  - loan-service/tests/LoanServicing.Loans.Domain.Tests/LoanDomainArchitectureTest.cs
  - loan-service/tests/LoanServicing.Loans.Domain.Tests/LoanServicing.Loans.Domain.Tests.csproj
  - loan-service/tests/LoanServicing.Loans.Domain.Tests/Model/LoanTest.cs
  - loan-service/tests/LoanServicing.Loans.Domain.Tests/Model/LoanTransitionTableTest.cs
---

Why TimeProvider: java.time.Clock has no BCL twin except System.TimeProvider. Use cases get the current date from an internal extension, DateOnly.FromDateTime(clock.GetLocalNow().DateTime), so the clock zone is respected like LocalDate.now(clock); a test clock must override LocalTimeZone as well as GetUtcNow. Why private protected: C# has no sealed interfaces, so LoanEvent is an abstract record whose private protected ctor keeps subtypes inside the domain assembly (same idiom as DomainException); the arch test asserts subtypes are sealed. Why LoanPropertyTest: verify.yaml selects properties with FullyQualifiedName~Property, and the Java name LoanPropertiesTest would not match. Property tests use plain FsCheck Check.One with WithMaxTest(1000), not FsCheck.Xunit, to stay independent of the xunit version. Why decimal: BigDecimal DECIMAL128 has 34 digits, decimal has 28-29, so the annuity uses exponentiation by squaring in decimal; results are rounded to 2 places so they differ only at sub-1e-20 half-cent knife-edges. Why internal: Java package-private markDelinquent and cure become internal with InternalsVisibleTo for the domain tests. Multi-file bash heredocs of this C# failed to parse in the Bash tool; the Write tool works.
