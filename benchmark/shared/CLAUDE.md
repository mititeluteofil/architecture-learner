# Project instructions (identical for every benchmark arm)

This is a Java 21 / Spring Boot 3.3 Maven multi-module project (Loan Servicing). Hexagonal architecture:
the domain has no framework or infrastructure imports; adapters depend on the application layer, never the reverse.

- Build and test with Maven (`mvn -q -B test`).
- Keep changes small and inside the task's scope. Follow the existing code style.
- Do not modify existing tests unless the task says so.
- When you finish, reply with a short summary of what you changed and which files.
