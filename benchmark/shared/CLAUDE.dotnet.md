# Project instructions (identical for every benchmark arm)

This is a .NET 10 / C# 14 solution (Loan Servicing), ported from a Java 21 / Spring Boot implementation. Hexagonal architecture:
the domain has no framework or infrastructure references; adapters depend on the application layer, never the reverse.

- Build and test from the workspace root with `dotnet build` and `dotnet test` (one solution file at the root).
- Keep changes small and inside the task's scope. Follow the existing code style.
- Do not modify existing tests unless the task says so.
- When you finish, reply with a short summary of what you changed and which files.
