# Clinic Appointment System — API

[![Clinic API CI](https://github.com/sief-elmenshawi/ClinicAppointmentSystem/actions/workflows/ci.yml/badge.svg)](https://github.com/sief-elmenshawi/ClinicAppointmentSystem/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)
![Architecture](https://img.shields.io/badge/Architecture-Clean%20%2B%20CQRS-0A7EA4)

A production-hardened backend API built with **.NET 10 / ASP.NET Core** demonstrating Clean Architecture with CQRS, JWT + rotating refresh-token authentication, concurrency-safe appointment booking, transactional Outbox notifications (SignalR + SMTP Email + HTTP/Webhook SMS), Redis caching, Hangfire background jobs, OpenTelemetry observability, and bilingual localization (`en` / `ar`).

## Tech Stack

| Layer | Technology |
|-------|------------|
| Language / Runtime | C# / .NET 10 |
| Web Framework | ASP.NET Core Web API (Controllers + SignalR + Health Checks) |
| Architecture | Clean Architecture (`Domain` / `Application` / `Infrastructure` / `API`) |
| CQRS & Validation | MediatR 14, FluentValidation 12, RFC 9110 `ProblemDetails` |
| Database | SQL Server + EF Core 10 (Code-First migrations, filtered unique indexes, `RowVersion`) |
| Caching | Distributed Redis (`StackExchange.Redis`) with in-memory fallback |
| Auth & RBAC | ASP.NET Core Identity + JWT Bearer + hashed rotating refresh tokens |
| Real-time & Messaging | SignalR (`/hubs/notifications`), Transactional Outbox (`OutboxMessages`), SMTP & HTTP SMS |
| Background Jobs | Hangfire 1.8 (hourly cleanup, 15-min reminders, daily token cleanup, 1-min outbox) |
| Observability | Serilog (Console + rolling files), OpenTelemetry (Traces & Metrics + OTLP), `/health` |
| Abuse Protection | Fixed-window rate limiting (`AuthPolicy`, `PublicReadPolicy`, `AuthenticatedWritePolicy`) |
| API Docs & Versioning | Swashbuckle Swagger UI (JWT Bearer enabled, dev only) + `Asp.Versioning` (`v1`) |
| Containers & CI | Dockerfile, Docker Compose (SQL Server + Redis + API), GitHub Actions CI |
| Testing | xUnit, Moq, FluentAssertions, `WebApplicationFactory`, EF InMemory, SQLite & SQL Server LocalDB |

## Solution Structure

Package-by-feature over a Clean Architecture layout:

- **`Clinic.Domain`** — Pure domain entities (`Appointment`, `Doctor`, `Patient`, `Department`, `Specialization`, `Notification`, `OutboxMessage`, `RefreshToken`, `AuditLog`, `DoctorWorkingHour`, `DoctorUnavailability`, `DoctorRating`), enums, and soft-delete contracts with zero external dependencies.
- **`Clinic.Application`** — CQRS commands, queries, DTOs, FluentValidation rules, MediatR pipeline behaviors (`LoggingBehavior`, `AuditLoggingBehavior`, `ValidationBehavior`), shared helpers (`AppointmentSlotChecker`, `IdentityAccountHelper`, `PaginationHelper`, `ClinicMetrics`), and localized `AppMessages` (`en` / `ar`).
- **`Clinic.Infrastructure`** — EF Core `ApplicationDbContext` (with global soft-delete query filters and entity configurations), migrations, Identity + JWT generator, Redis `CacheService`, `ClinicClock`, `OutboxProcessor`, `EmailService`, `SmsSender`, Hangfire jobs (`AppointmentCleanupService`, `AppointmentReminderService`, `RefreshTokenCleanupService`), and seeders (`RoleSeeder`, `AdminSeeder`, `ClinicSeeder`).
- **`Clinic.API`** — Versioned REST controllers inheriting from `ApiControllerBase`, `NotificationsHub` (SignalR), `ExceptionHandlingMiddleware`, `HangfireAdminAuthFilter`, rate limiting, CORS, OpenTelemetry, and startup orchestration.
- **`Clinic.Tests`** — 45 automated tests covering unit/handler logic, HTTP integration flows, SQLite relational constraint enforcement, and SQL Server LocalDB E2E verification.

Feature areas: `Admin`, `Appointments`, `Auth`, `Clinics`, `Doctors`, `Notifications`, `Patients`, `Specializations`.

## Core Features

- **Auth, RBAC & Account Lifecycle** — Register (`Patient`), login, rotating refresh tokens (`POST /api/auth/refresh`), logout revocation (`POST /api/auth/logout`), email confirmation (`POST /api/auth/confirm-email`), forgot/reset password (`POST /api/auth/forgot-password`, `POST /api/auth/reset-password`), and password change (`POST /api/auth/change-password`). Three roles (`Admin` / `Doctor` / `Patient`).
- **Concurrency-Safe Appointment Booking** — App-level slot validation (`AppointmentSlotChecker` with exact `Ticks` boundary & shift-end checks) backed by a filtered unique SQL Server index on `(DoctorId, AppointmentDateTime) WHERE [Status] <> 4` and optimistic concurrency (`RowVersion`). Race conflicts return `409 Conflict` via `DbExceptionHelper`.
- **Full Appointment State Machine** — Create, view (`GET /api/appointments/{id}` + filtered/paged admin, doctor, and patient lists), reschedule (with reconfirmation outbox notification), cancel, confirm, complete (requires `Confirmed`), mark no-show, and rate after completion.
- **Doctor Scheduling Model** — Weekly working hours (`00:00`–`24:00` validated), configurable slot durations (`10`–`120` min), unavailability dates, cached available-slot calculation, and per-day clinic availability (`GET /api/clinics/day`).
- **Transactional Outbox & Real-time Notifications** — Booking, confirmation, cancellation, rescheduling, 24-hour reminders, email verification, and password resets enqueue `OutboxMessages` processed safely with `WITH (UPDLOCK, READPAST)` batch prefetching, independent SMS retry (`SendDoctorSms`), SignalR push (`/hubs/notifications`), SMTP email, and HTTP/webhook SMS.
- **Doctor & Patient Profiles + Soft Delete** — Profile endpoints (`GET/PUT /api/doctors/me`, `GET/PUT /api/patients/me`, `PUT /api/doctors/{id}`). Deleting a doctor soft-deletes the profile, cancels upcoming appointments with patient notifications, revokes refresh tokens, and locks out the Identity user; Admins can inspect and restore soft-deleted doctors (`GET /api/doctors/deleted`, `POST /api/doctors/{id}/restore`).
- **Admin Dashboard, Audit Logs & Dead-Letter Recovery** — Daily overview (`GET /api/AdminDashboard`), filterable audit trail (`GET /api/AdminDashboard/audit-logs`), and outbox dead-letter inspection/retry (`GET /api/AdminDashboard/outbox-dead-letters`, `POST /api/AdminDashboard/outbox/{id}/retry`).
- **Background Jobs (Hangfire)** — Hourly stale-pending cancellation (with cache invalidation + cancellation outbox), 15-minute upcoming appointment reminders, daily expired refresh-token cleanup, and 1-minute outbox processing.

## Security & Reliability Hardening

- **No committed production secrets** — `appsettings.json` contains a placeholder; startup fails fast unless a 32+ char `JwtSettings__Secret` is provided, and committed `DevOnly` secrets are rejected outside `Development`.
- **Hashed, rotating refresh tokens & immediate JWT revocation** — Refresh tokens are stored as SHA-256 hashes; replaying a revoked token revokes all active tokens for that user. Changing/resetting a password or deactivating a doctor rotates the Identity `SecurityStamp` (published to Redis/cache) and revokes refresh tokens, causing existing JWT access tokens to be rejected immediately via `OnTokenValidated`.
- **Anti-IDOR ownership checks** — Patients and doctors can only read/mutate their own appointments and profiles (`403 Forbidden` otherwise, with `Admin` bypass where appropriate).
- **Safe Audit Logging** — `AuditLoggingBehavior` records both `Result.Failure` and exception failures accurately (`IsSuccessful`), clears poisoned tracked entities before saving, truncates oversized payloads (`4000` chars), and recursively redacts sensitive keys (`password`, `token`, `secret`, `medicalhistory`, `notes`, `comment`, `email`, `phonenumber`).
- **Structured Errors (`ProblemDetails`)** — `ValidationBehavior` + `ExceptionHandlingMiddleware` emit RFC 9110 `ProblemDetails` with per-field `errors` dictionaries without leaking stack traces.
- **Rate Limiting & Proxy Support** — Partitioned by `UserId` when authenticated (IP fallback for anonymous endpoints) across `AuthPolicy` (5/min), `PublicReadPolicy` (120/min), and `AuthenticatedWritePolicy` (60/min), with configurable `ForwardedHeaders`.

## API Endpoints Overview

| Area | Key Endpoints |
|------|---------------|
| **Auth** | `POST /api/auth/register`, `login`, `refresh`, `logout`, `confirm-email`, `forgot-password`, `reset-password`, `change-password` |
| **Appointments** | `GET /api/appointments`, `GET /{id}`, `GET doctor/{doctorId}`, `GET patient/{patientId}`, `POST /api/appointments`, `PUT /{id}/confirm`, `reschedule`, `complete`, `no-show`, `DELETE /{id}/cancel`, `POST /{id}/rate` |
| **Doctors** | `GET /api/doctors`, `GET /deleted`, `POST /api/doctors`, `PUT /{id}`, `DELETE /{id}`, `POST /{id}/restore`, `GET/PUT /api/doctors/me`, `GET/POST/DELETE /{doctorId}/working-hours`, `GET/POST/DELETE /{doctorId}/unavailability`, `GET /{doctorId}/available-slots`, `GET /{doctorId}/ratings`, `GET /by-specialization/{specializationId}` |
| **Patients** | `POST /api/patients`, `GET/PUT /api/patients/me` |
| **Clinics & Specializations** | `GET/POST /api/clinics`, `PUT/DELETE /api/clinics/{id}`, `GET /api/clinics/day`, `GET/POST /api/specializations`, `PUT/DELETE /api/specializations/{id}` |
| **Notifications & Hub** | `GET /api/notifications`, `PUT /api/notifications/read-all`, SignalR Hub `/hubs/notifications` |
| **Admin & Ops** | `GET /api/AdminDashboard`, `GET /audit-logs`, `GET /outbox-dead-letters`, `POST /outbox/{id}/retry`, `/hangfire`, `/health`, `/health/live`, `/health/ready` |

*(All API controllers support both `/api/<controller>` and `/api/v1/<controller>` via `Asp.Versioning`.)*

## Getting Started

### Local Development (.NET 10 SDK + SQL Server / LocalDB)

```bash
dotnet restore Clinic.APISolution.slnx
dotnet run --project Clinic.API
```

- **API:** `http://localhost:5136`
- **Swagger UI:** `http://localhost:5136/swagger` (Development only — includes Bearer JWT Authorize button)
- **Health checks:** `http://localhost:5136/health`
- **Hangfire Dashboard:** `http://localhost:5136/hangfire`

### Docker Compose (SQL Server + Redis + API)

Copy `.env.example` to `.env`, set strong values for `MSSQL_SA_PASSWORD` and `JWT_SECRET` (32+ chars), then run:

```bash
cp .env.example .env
docker compose up --build -d
```

- **API:** `http://localhost:8080`
- **Health live check:** `http://localhost:8080/health/live`

### Free Cloud Deployment (Render + Neon.tech + Upstash)

The solution supports **PostgreSQL** (`Database:Provider=Postgres`) alongside SQL Server so you can deploy for free:

1. **PostgreSQL ([Neon.tech](https://neon.tech))** — Create a free PostgreSQL database and copy the `postgresql://...` connection string.
2. *(Optional)* **Redis ([Upstash](https://upstash.com))** — Create a free Redis database and copy the `rediss://...` connection string (if omitted, the API falls back to distributed in-memory cache).
3. **Web Service ([Render](https://render.com))** — Create a new **Blueprint** (using `render.yaml`) or **Docker Web Service** from this repository and set:
   - `ConnectionStrings__DefaultConnection` = your Neon `postgresql://...` URL (or `DATABASE_URL`)
   - `Database__Provider` = `Postgres`
   - `Database__ApplyMigrationsOnStartup` = `true`
   - `JwtSettings__Secret` = 32+ char random secret (auto-generated by `render.yaml`)
   - `AdminSeed__Email` / `AdminSeed__Password` = your production admin credentials
   - `Cors__AllowedOrigins__0` = your frontend URL (e.g. Vercel / Netlify URL)
   - `ForwardedHeaders__TrustAllProxies` = `true`
   - *(Optional)* `ConnectionStrings__Redis` = your Upstash `rediss://...` URL

On startup, `PostgresApplicationDbContext` automatically applies `Persistence/MigrationsPostgres` and configures Hangfire with PostgreSQL storage.

### Configuration

| Key | Default | Description |
| --- | --- | --- |
| `Database__Provider` | `SqlServer` | `SqlServer` or `Postgres` (auto-detected if connection string starts with `postgres://` / `postgresql://` / `Host=`) |
| `ConnectionStrings__DefaultConnection` | Local SQL Server | SQL Server connection string or PostgreSQL URI/connection string (also reads `DATABASE_URL`) |
| `ConnectionStrings__Redis` | (unset) | Redis connection string or `rediss://` URI (falls back to distributed in-memory cache if unset) |
| `JwtSettings__Secret` | (required) | 32+ char signing key (**Production fails fast if missing or placeholder**) |
| `JwtSettings__ExpiryMinutes` | `15` (prod) / `60` (dev) | JWT access token lifetime in minutes |
| `AuthSettings__RequireConfirmedEmail` | `false` | Require confirmed email before login |
| `Cors__AllowedOrigins__0` | `http://localhost:5173` | Allowed frontend origin(s) (`AllowedOrigins__0`, `AllowedOrigins__1`, ...) |
| `Clinic__TimeZoneId` | Local server timezone | Explicit clinic timezone (e.g. `Africa/Cairo`) for slots & cleanup |
| `HttpsRedirection__Enabled` | `false` | Enable HTTPS redirection outside Development |
| `ForwardedHeaders__TrustAllProxies` | `false` | Trust `X-Forwarded-*` headers from reverse proxies (or set `KnownProxies`/`KnownNetworks`) |
| `AdminSeed__Email` / `AdminSeed__Password` | `admin@clinic.com` / (dev only) | Initial Admin credentials for startup seeding |
| `Database__ApplyMigrationsOnStartup` | `true` in Dev | Apply EF Core migrations automatically on startup |
| `Database__SeedOnStartup` | `true` in Dev | Seed sample departments, doctors, patient, and appointments |
| `EmailSettings__Enabled` / `EmailSettings__Host` | `false` | Enable real SMTP email delivery (`Port`, `Username`, `Password`, `FromAddress`) |
| `SmsSettings__Enabled` / `SmsSettings__WebhookUrl` | `false` | Enable HTTP/webhook SMS delivery (`BearerToken`, `FromNumber`) |
| `Hangfire__DashboardUser` / `Hangfire__DashboardPassword` | (unset) | Optional Basic Auth credentials for `/hangfire` browser access |
| `OpenTelemetry__OtlpEndpoint` | (unset) | OTLP collector endpoint for distributed traces and metrics |

## Running the Tests

```bash
dotnet test Clinic.APISolution.slnx
```

The test suite includes **60 tests** across:
- **Unit & Handler Tests** — `CreateAppointmentCommandHandlerTests`, `CreateSpecializationCommandHandlerTests`, `ComprehensiveHandlerTests`, `DeepAuditRegressionTests`.
- **HTTP Integration Tests** — `ApiIntegrationTests` via `WebApplicationFactory<Program>` (auth, refresh rotation + reuse detection, RBAC, localization, validation `ProblemDetails`, clinics/specializations, working hours, audit logs).
- **Relational & Provider Tests** — `RelationalDbTests` (SQLite in-memory enforcing filtered unique indexes, foreign keys, and relational `ExecuteUpdate`/`ExecuteDelete` SQL paths), `LocalDbE2ETests` (SQL Server LocalDB migrations, `SqlException` `2601`/`2627`, and `WITH (UPDLOCK, READPAST)` outbox locking when LocalDB is available), and `PostgresSupportTests` (Neon/Upstash URI normalization, PostgreSQL `23505` unique violation detection, `xmin` concurrency & filtered index model verification).

## Related

- **Frontend:** [ClinicFrontend](https://github.com/sief-elmenshawi/ClinicFrontend) — React + Vite + Tailwind SPA consuming this API.
