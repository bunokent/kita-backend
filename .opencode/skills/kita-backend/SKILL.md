---
name: KITA Backend
description: Maintain the KITA ASP.NET Core API, PostgreSQL model, security, local setup, and documentation as the system evolves.
---

# KITA Backend Maintenance

Use this skill when changing `KitaBackend`, its API behavior, persistence, authentication, configuration, migrations, tests, or development/deployment workflow.

## Project context

- KITA is a personal school-garden and Gulayan sa Paaralan Program ledger created for the developer's mother, a school GPP Coordinator.
- The frontend is maintained separately in `../kita-frontend`; do not change it unless the user explicitly asks.
- The stack is .NET 10 / ASP.NET Core, EF Core, PostgreSQL, JWT bearer authentication, and xUnit.
- API endpoints require authentication by default except the login endpoint. Keep this security posture unless explicitly directed otherwise.
- Treat this as a school-records application: protect secrets and data, validate inputs, and avoid logging credentials or sensitive records.

## Documentation is part of every system change

Whenever a backend system change is made—including API routes/contracts, entities, database schema, migrations, dependencies, configuration, environment variables, authentication, tests, or local/deployment workflow—review `README.md` and the configuration examples in the same task:

1. Update `README.md` so the architecture, capabilities, configuration, database setup, commands, and tests remain accurate.
2. Keep any environment/configuration example in sync with actual application behavior. Do not add a `.env.example` unless the runtime actually loads dotenv files; this project uses .NET configuration and User Secrets by default.
3. Document new settings by their .NET configuration key and explain the safe local/deployment mechanism. Never put real passwords, signing keys, or connection credentials in tracked files.
4. When schema behavior changes, update the migration guidance and test instructions; verify docs against `Program.cs`, project files, and launch settings.

## Working and verification

- From the repository root, run `dotnet test KitaBackend.slnx` after relevant changes.
- Build with `dotnet build KitaBackend.slnx` when project/build configuration changes.
- Review generated migrations and maintainers' existing data carefully; never reset or discard user data.
- Keep changes in the backend repository and leave them uncommitted unless the user asks for a commit.
