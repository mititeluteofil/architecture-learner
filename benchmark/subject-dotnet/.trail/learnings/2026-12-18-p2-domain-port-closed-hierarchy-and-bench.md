---
title: "P2 domain port: closed hierarchy and rounding modes"
author: Bench
date: 2026-12-18
branch: master
id: l-64db4712
scope: repo
status: active
src: agent
---

C# 14 has no sealed interfaces and no exhaustiveness check over class hierarchies. LoanState is an abstract record with a private ctor and nested sealed records, so no subtype can exist outside it. Each Loan command is one switch listing all 5 states plus a trailing 'UnreachableException' arm (without it CS8509 fails the build under TreatWarningsAsErrors). A sixth state is caught by the reflection test in LoanTransitionTableTest, not by the compiler. Rounding: Java RoundingMode becomes MidpointRounding (HALF_UP=AwayFromZero, HALF_EVEN=ToEven, DOWN=ToZero, CEILING=ToPositiveInfinity, FLOOR=ToNegativeInfinity), per the stack idioms. Java UP, HALF_DOWN and UNNECESSARY have no equivalent. Money is decimal (28 digits), normalised by dividing by 1.000...0m to strip trailing zeros.
