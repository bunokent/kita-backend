<p align="center">
  <img src="docs/kita-logo.svg" width="88" height="88" alt="KITA garden ledger logo" />
</p>

<h1 align="center">KITA · School Garden &amp; GPP Ledger API</h1>

<p align="center">
  A secure API for school garden activity, school-year finances, and GPP coordination records.
</p>

<p align="center">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512bd4?logo=dotnet&logoColor=white" />
  <img alt="C sharp" src="https://img.shields.io/badge/C%23-14-512bd4?logo=csharp&logoColor=white" />
  <img alt="ASP.NET Core" src="https://img.shields.io/badge/ASP.NET_Core-Web_API-512bd4?logo=dotnet&logoColor=white" />
  <img alt="Entity Framework Core" src="https://img.shields.io/badge/Entity_Framework_Core-10-512bd4?logo=nuget&logoColor=white" />
  <img alt="PostgreSQL" src="https://img.shields.io/badge/PostgreSQL-Database-4169e1?logo=postgresql&logoColor=white" />
</p>

> **A personal project, made with care.** I built KITA for my mom, who serves as a Gulayan sa Paaralan Program (GPP) Coordinator at her school. The API supports a practical digital ledger for coordinating garden activity and keeping school-year records organized.

<p align="center">
  <img src="docs/preview.png" width="720" alt="KITA application preview" />
</p>

KITA is an independent personal project, not an official government or Department of Education system. The frontend is maintained separately in [`kita-frontend`](../kita-frontend/README.md).

## Responsibilities

- Provides authenticated endpoints for school years, lookups, vegetable sales, other income, expenses, and planting records with quantity-per-status tracking. A planting holds allocations per stage (e.g. 10 plots planted can move 5 to growing and 5 to failed in one call via `POST /plantings/{id}/move`). Status moves forward only (planted → growing → harvesting → finished); failed is allowed at any stage, and finished/failed are terminal. Planting quantities use "pc" (piece) or "plot" units, separate from the sales unit table. Every move is logged in the status history with the quantity at that stage.
- Manages the vegetable reference list, including times planted and date created; vegetables already used in sales or plantings are protected from deletion.
- Produces dashboard and school-year reports for the frontend.
- Persists ledger data in PostgreSQL through Entity Framework Core migrations.
- Uses JWT bearer authentication with two-factor sign-in; API routes require authentication by default, except login, 2FA verification, and the password-reset endpoints.
- Seeds initial reference data, creates the coordinator account from a seed email when configured, and fills empty ledger tables with the S.Y. 2026-27 records (sales, other income, expenses, and plantings back-computed from the harvest dates). Ledger seeding never overwrites existing entries.
- Sends transactional emails over the Brevo API: password-reset links, 2FA sign-in codes, password-change notifications, and security sign-in alerts with device and IP details.
- Serves Swagger UI in Development for local API exploration.

## Technology

| Area | Technologies |
| --- | --- |
| Runtime and API | .NET 10, ASP.NET Core Web API, C# 14 |
| Data access | Entity Framework Core 10, Npgsql provider |
| Database | PostgreSQL |
| Authentication | JWT bearer tokens |
| API documentation | Swashbuckle / Swagger UI (Development only) |
| Tests | xUnit |

The badges above display the technology logos using Shields.io. They do not add application dependencies.

## Run locally

### Requirements

- .NET 10 SDK
- PostgreSQL available locally
- The KITA frontend for the complete application experience (see [`kita-frontend`](../kita-frontend/README.md))

### 1. Create a local database

Create an empty PostgreSQL database named `kita_gpp` (or choose another name and use it in the connection string below). For example, from `psql`:

```sql
CREATE DATABASE kita_gpp;
```

### 2. Configure secrets for Development

The backend uses .NET configuration and User Secrets; it does not load `.env` files. From the repository root, store the local database connection, a private JWT signing key of at least 32 characters, and the initial coordinator account (email + password):

```bash
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=kita_gpp;Username=postgres;Password=YOUR_LOCAL_POSTGRES_PASSWORD" --project KitaBackend/KitaBackend.csproj
dotnet user-secrets set "Jwt:Key" "REPLACE_WITH_A_PRIVATE_RANDOM_KEY_OF_AT_LEAST_32_CHARACTERS" --project KitaBackend/KitaBackend.csproj
dotnet user-secrets set "Seed:CoordinatorEmail" "you@example.com" --project KitaBackend/KitaBackend.csproj
dotnet user-secrets set "Seed:CoordinatorPassword" "CHOOSE_A_PRIVATE_LOCAL_PASSWORD" --project KitaBackend/KitaBackend.csproj
```

PowerShell supports the same commands. These values are stored outside the repository. Do not commit credentials, signing keys, or production secrets. Sign-in is by email: the seeder creates the coordinator account from `Seed:CoordinatorEmail`, and only when an email is set. If `Seed:CoordinatorPassword` is not set, the account uses the default local password `gpp123`; set the secret to use a private password instead. The seed only runs when the users table is empty, so changing these settings does not change an existing account.

Optional settings can be supplied through User Secrets or environment variables using .NET's double-underscore convention, for example `Jwt__Issuer`, `Jwt__Audience`, `Jwt__ExpiresHours`, `Cors__Origins__0`, and the `Brevo__*` keys used for password-reset email. The default Development frontend origin is `http://localhost:5173`.

### 3. Start the API

From the repository root:

```bash
dotnet run --project KitaBackend/KitaBackend.csproj --launch-profile http
```

The API listens at <http://localhost:5081>. On the first Development launch, EF Core applies the checked-in migrations and the seeder inserts initial reference data. Swagger UI is available at <http://localhost:5081/swagger>.

### 4. Start the frontend

In a second terminal, follow the [frontend local setup](../kita-frontend/README.md#run-locally). Its default API URL points to `http://localhost:5081/api`.

## Tests and database migrations

Run the backend test suite from the repository root:

```bash
dotnet test KitaBackend.slnx
```

Development startup applies existing migrations automatically, and the Render deployment does the same through `RunMigrationsOnStartup=true` (see [Deploy to Render](#deploy-to-render)). To apply migrations to a database manually instead — for example, a database you manage outside the app:

```bash
dotnet ef database update --project KitaBackend/KitaBackend.csproj
```

If the EF CLI is not installed, install it with `dotnet tool install --global dotnet-ef`. Create and review new migrations when the data model changes; do not edit an already-applied production migration.

## Configuration reference

| Setting | Required | Purpose |
| --- | --- | --- |
| `ConnectionStrings:Default` | Yes | PostgreSQL connection string |
| `Jwt:Key` | Yes | Private signing key; at least 32 characters |
| `Jwt:Issuer` | No | Token issuer; defaults to `kita` |
| `Jwt:Audience` | No | Token audience; defaults to `kita-web` |
| `Jwt:ExpiresHours` | No | Login token lifetime; defaults to 8 hours |
| `Cors:Origins` | No | Allowed browser origins; configured in `appsettings.json` for local development |
| `Seed:CoordinatorEmail` | No | Email of the coordinator account created on first seed; no account is created when unset |
| `Seed:CoordinatorPassword` | No | Password for that account; defaults to `gpp123` when unset |
| `App:FrontendUrl` | No | Frontend base URL used to build password-reset links |
| `Auth:ResetTokenMinutes` | No | Password-reset token lifetime; defaults to 60 minutes |
| `Auth:TwoFactorTokenMinutes` | No | Two-factor sign-in token lifetime; defaults to 10 minutes |
| `Auth:PasswordChangeOtpMinutes` | No | Password-change email code lifetime; defaults to 10 minutes |
| `Auth:PasswordChangeGrantMinutes` | No | Lifetime of the change grant issued after OTP verification; defaults to 5 minutes |
| `Brevo:ApiKey` | For transactional email | Brevo API key from Brevo → SMTP & API → API Keys. Supply by environment variable, never in `appsettings.json` |
| `Brevo:FromEmail` | For transactional email | Verified sender email in Brevo (Senders & domains) |
| `Brevo:FromName` | For transactional email | Sender name shown in the email; defaults to `KITA GPP` |

Secrets are supplied locally through .NET User Secrets and in deployment through the host's secret/environment configuration. A backend `.env.example` is intentionally not provided because ASP.NET Core does not load dotenv files by default.

## Deploy to Render

The API ships as a Docker image and is set up to run on [Render](https://render.com) with an external [Supabase](https://supabase.com) PostgreSQL database. Two files at the repository root drive the deployment:

- `Dockerfile` — multi-stage .NET 10 build. Kestrel binds `0.0.0.0:10000`, the port Render routes traffic to.
- `render.yaml` — a Render Blueprint that provisions the web service. No Render Postgres is created; the database is Supabase.

### 1. Prepare the database connection

In Supabase open **Project Settings → Database → Connection string** and copy the **direct** connection URI:

```text
postgresql://postgres:[PASSWORD]@db.[PROJECT-REF].supabase.co:5432/postgres
```

Prefer the direct connection (port `5432`) over the transaction-mode pooler (port `6543`): EF Core relies on prepared statements, which transaction pooling can break. The app converts this URI to Npgsql's `Host=…;…` format and enables TLS automatically, so it can be pasted as-is.

### 2. Create the service

1. Push this repository to GitHub.
2. In Render choose **New → Blueprint** and connect the repository. If the repository also contains the frontend, set **Root Directory** to `KitaBackend`; otherwise leave it at the default.
3. Render reads `render.yaml` and creates the `kita-api` web service.

### 3. Set the secrets

Before the first deploy, open the service's **Environment** tab and set:

| Variable | Value |
| --- | --- |
| `ConnectionStrings__Default` | The Supabase connection URI from step 1 |
| `Seed__CoordinatorEmail` | The coordinator's sign-in email |
| `Seed__CoordinatorPassword` | The login password for that account |
| `Jwt__Key` | Auto-generated by Render; replace it if it is shorter than 32 characters |
| `Brevo__ApiKey` | Your Brevo API key (Brevo → SMTP & API → API Keys) |
| `Brevo__FromEmail` | Your verified sender email in Brevo (Senders & domains) |
| `Brevo__FromName` | Sender name shown in the email; already set to `KITA GPP` by the Blueprint |
| `App__FrontendUrl` | Your deployed frontend URL — used to build the reset link; keep it equal to the CORS origin |
| `Cors__Origins__0` | Your deployed frontend URL, e.g. `https://your-frontend.onrender.com` |

`ASPNETCORE_ENVIRONMENT`, `RunMigrationsOnStartup`, `Brevo__FromName`, and `PORT` are already set by the Blueprint.

### 4. Deploy

Trigger the deploy. On first boot the app applies the EF migrations to Supabase, seeds the units, vegetables, the active school year, the coordinator account, and the S.Y. 2026-27 ledger (sales, other income, expenses, and plantings from the coordinator's records). Render then health-checks `GET /health`, which returns `200` when the database is reachable and `503` otherwise.

### Notes

- **Set `Seed__CoordinatorEmail` and `Seed__CoordinatorPassword` before the first successful boot.** The seeder only runs when the users table is empty, and only creates the account when an email is present; if the app boots first, the account uses the built-in default `gpp123` and will not pick up a later change.
- **Password resets need the Brevo API.** Set `Brevo__ApiKey` and `Brevo__FromEmail` (and `App__FrontendUrl` for the reset link) or the "forgot password" email will not be delivered. The endpoint always returns the same response, so it never reveals whether an account exists.
- **Brevo requires a verified sender.** The email in `Brevo__FromEmail` must be verified in Brevo under **Senders & domains** before Brevo will accept it.
- **Free tier cold starts.** A spun-down free instance can delay the first request by roughly 50 seconds. Change `plan: free` to `plan: starter` in `render.yaml` to keep the service awake.
- **Port.** The Dockerfile pins `ASPNETCORE_HTTP_PORTS=10000` to match Render's default `PORT`. If you change the service port in Render, update that value too.

## Repository layout

- `KitaBackend/Controllers/` — authenticated API endpoints
- `KitaBackend/Data/` — database context, migrations, and seed logic
- `KitaBackend/Models/` and `KitaBackend/Dtos/` — persisted entities and API contracts
- `KitaBackend/Reports/` — report-generation code
- `Kita.Tests/` — automated tests

---

Built to support school garden coordination with dependable records and a clear separation between the API and its frontend.
