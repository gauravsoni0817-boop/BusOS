# BusOS

BusOS is a production-oriented bus mobility ecosystem built with ASP.NET Core, Blazor, .NET MAUI, Entity Framework Core, PostgreSQL/PostGIS, Redis, SignalR, and xUnit.

## Phase 1 status

- .NET 10-targeted solution and shared contracts
- ASP.NET Core Web API
- Blazor Server control center shell
- Responsive navy/electric-blue design system
- PostgreSQL/PostGIS and Redis Docker services
- Container definitions for API and web applications
- Health contract and initial xUnit verification

## Folder structure

```text
BusOS/
├── src/
│   ├── BusOS.Api/          # ASP.NET Core API and controllers
│   ├── BusOS.Contracts/    # Cross-project API and UI contracts
│   ├── BusOS.Shared/       # Shared platform primitives
│   └── BusOS.Web/          # Owner/admin Blazor control center shell
├── tests/
│   └── BusOS.Tests/        # xUnit unit and future integration tests
├── docker-compose.yml
└── BusOS.sln
```

## Development

```powershell
dotnet restore BusOS.slnx
dotnet build BusOS.slnx
dotnet test BusOS.slnx
dotnet run --project src/BusOS.Api/BusOS.Api.csproj
dotnet run --project src/BusOS.Web/BusOS.Web.csproj
```

OpenAPI is available at `/openapi/v1.json` in Development.

## Environment

Use environment variables or user secrets for credentials. The Compose configuration uses development-only placeholder database credentials and must not be deployed unchanged.

## Known limitations

- Docker Desktop/CLI is not installed in the current environment.
- MAUI workloads are installed only through a preview .NET 11 manifest; mobile projects are deferred until a compatible stable MAUI workload is available.
- PostgreSQL migrations, authentication, payment providers, OTP providers, GPS ingestion, and Redis integration begin in later phases.
- The workspace's Windows Application Control policy blocks execution of newly built .NET executables and test assemblies (error 0x800711C7). Restore/build verification succeeds; runtime and test execution require policy approval.

## Verification

- Solution restore: succeeded.
- Solution build: succeeded with 0 warnings and 0 errors.
- Health and contract source: implemented.
- Test discovery/assembly execution: blocked by host Application Control policy.
- API smoke run: blocked by host Application Control policy.

## API and UI

- API health endpoint: `GET /api/health`
- Development OpenAPI document: `/openapi/v1.json`
- Blazor overview: `/`
- Architecture page: `/architecture`

## Phase 2 plan

Implement ASP.NET Core Identity, role and permission models, tenant context, JWT access/refresh authentication, secure session and refresh-token storage, password recovery, email verification, and privileged MFA hooks.

## Phase 2 status

- Custom ASP.NET Core Identity user and role types.
- PostgreSQL/EF Core identity context for tenants, memberships, refresh sessions, and audit logs.
- Registration, email verification, login, MFA verification, password recovery, refresh rotation, logout, and session management endpoints.
- Refresh tokens are stored only as SHA-256 hashes.
- JWT tenant and role claims are derived server-side; frontend-supplied tenant/role values are not accepted.
- Fine-grained permission authorization handler.
- Fixed-window rate limiting on authentication endpoints.
- Development email adapter logs delivery attempts without simulating successful external delivery.
- JWT and refresh configuration are environment-backed.

## Authentication configuration

Set these environment variables before production login:

- `JWT__SIGNINGKEY` or `BusOS__Jwt__SigningKey`: at least 32 bytes.
- `JWT__ISSUER`: defaults to `BusOS`.
- `JWT__AUDIENCE`: defaults to `BusOS.Clients`.
- `ConnectionStrings__BusOs`: PostgreSQL connection string.

Never use the Docker Compose placeholder credentials or an empty JWT signing key outside local development.

## Phase 2 API endpoints

- `POST /api/auth/register`
- `POST /api/auth/verify-email`
- `POST /api/auth/login`
- `POST /api/auth/refresh`
- `POST /api/auth/forgot-password`
- `POST /api/auth/reset-password`
- `POST /api/auth/logout`
- `GET /api/auth/sessions`
- `DELETE /api/auth/sessions/{sessionId}`

## Phase 2 known limitations

- EF migration generation is blocked by host Application Control when the EF tool attempts to load `BusOS.Api.dll`.
- PostgreSQL and Redis services require Docker/Desktop infrastructure unavailable in this environment.
- External email delivery is not operational; the development adapter does not send or claim to send real email.
- MFA uses Identity authenticator TOTP verification. Authenticator enrollment/UI remains a later application phase.
- Identity database schema migration is scheduled for Phase 3 alongside PostgreSQL/PostGIS provisioning.
