# Project instructions (identical for every benchmark arm)

This is a .NET 10 / C# 14 (`net10.0`, ASP.NET Core 10) solution (Loan Servicing). Hexagonal architecture:
the domain has no framework or infrastructure references; adapters depend on the application layer, never the reverse.

- Build and test with the dotnet CLI from the workspace root (`dotnet build --nologo -v q`, `dotnet test --nologo -v q`).
- Keep changes small and inside the task's scope. Follow the existing code style.
- Do not modify existing tests unless the task says so.
- When you finish, reply with a short summary of what you changed and which files.
