# Logistic System API (ASP.NET Core 10 + Supabase PostgreSQL)

REST API under `/api/v1`. It is the only component that connects to the database.

## Prerequisites

Run `database/schema.sql` and your edited `database/seed_users.sql` in the Supabase SQL Editor first. The API does not create or migrate tables.

## Secrets

Never put secrets in `appsettings*.json`. Use user-secrets locally and environment variables when deployed (`__` replaces `:`).

```bash
cd backend/AshPro.Api
dotnet user-secrets set "ConnectionStrings:Supabase" "Host=<project-ref>.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.<project-ref>;Password=<db-password>;SSL Mode=Require;Search Path=ashpro,extensions,public"
dotnet user-secrets set "Jwt:Key" "$(openssl rand -base64 48)"
# Optional, needed for OTP login and password reset emails:
dotnet user-secrets set "Smtp:Host" "<smtp-host>"
dotnet user-secrets set "Smtp:Username" "<smtp-user>"
dotnet user-secrets set "Smtp:Password" "<smtp-password>"
dotnet user-secrets set "Smtp:FromAddress" "<no-reply@yourcompany.com>"
dotnet run --launch-profile http   # http://localhost:5257
```

`appsettings.example.json` lists every option.

## Deploy on Railway (Docker)

`backend/Dockerfile` builds the API; `railway.json` sets the Dockerfile builder and the `/health` health check. `AshPro.Api/appsettings.Production.json` holds the non-secret production settings: the Supabase session-pooler host and user (no password), `SameSite=None` for the cookie, and proxy-header trust.

1. Push the backend to GitHub. Do not upload `AshPro.Api/bin/` or `AshPro.Api/obj/`.
2. Railway → New Project → Deploy from GitHub repo.
3. Service → Settings:
   - If the repository root *is* the backend folder: Root Directory empty, Config file path `/railway.json`.
   - If the repository contains a `backend/` folder: Root Directory `/backend`, Config file path `/backend/railway.json`.
4. Service → Variables (secrets only):

   | Variable | Value |
   | :--- | :--- |
   | `Database__Password` | Supabase database password, as is (no percent-encoding) |
   | `Jwt__Key` | `openssl rand -base64 48` |
   | `Cors__AllowedOrigins__0` | frontend URL, e.g. `https://ashpro.vercel.app` (no trailing slash) |
   | `Smtp__Host`, `Smtp__Port`, `Smtp__Username`, `Smtp__Password`, `Smtp__FromAddress` | optional; OTP login and password-reset email |

   The image sets `ASPNETCORE_ENVIRONMENT=Production`; Railway sets `PORT`. To use another database, override the whole string with `ConnectionStrings__Supabase`.
5. Settings → Networking → Generate Domain, then check `https://<api-domain>/health` returns 200. A failing health check usually means a wrong password.

Build and run the image yourself (Docker Desktop):

```bash
docker build -t ashpro-api backend
docker run --rm -p 5257:8080 -e Database__Password="<db-password>" -e Jwt__Key="<secret>" -e Cors__AllowedOrigins__0="http://localhost:3000" ashpro-api
```

Pass secrets only as runtime variables, never as build args; build args are stored in image metadata. `backend/.dockerignore` keeps `.env*`, `bin/`, `obj/` and `database/` out of the image.

## Where values live

| Value | Source |
| :--- | :--- |
| Company name, contacts, currency, locale, expiry/report/OTP settings | `app_setting` table (editable via `PUT /settings`) |
| Roles, role descriptions, permissions | `role`, `permission`, `role_permission` |
| Status, payment mode, fuel type, expense category and other lists | lookup tables, served by `GET /reference-data` |
| Trip billing, wages, balances, ledger, liquidity, site progress | database views (`v_*`), mapped as keyless entities |
| Connection string, JWT key, SMTP credentials | secrets only |

## Design

- `Services/*` hold business rules; controllers only bind, authorize (`[RequirePermission]`) and return.
- Money movements use the `money_transaction` supertype. They are cancelled, never edited or deleted.
- Site rates and driver wages are immutable history; changes start a new period.
- Soft-deleted master data is filtered with `.Active()` so history keeps its references.
- Shared building blocks, so each rule exists once:
  - `Data/QueryExtensions.cs`: `GetActiveAsync`/`FindActiveAsync`/`EnsureActiveAsync<T>` (active row by key or 404), paging, and the money-list helpers `InDateRange`, `NotCancelled`, `NewestFirst`, `ToMoneyPageAsync`.
  - `Services/Common/RecordLifecycle.cs`: the one implementation of archive (soft delete) and cancel, both audited.
  - `MoneyMapping.ToDto()`: the one definition of how a money transaction is returned.
  - `ILookupValidator.RequireAsync`: validates any lookup code (simple tables by name, typed ones such as `PaymentMode`, `Role`, `SiteStatus` by type).
  - `TimeProvider` is injected wherever the current date matters; nothing reads `DateTime.UtcNow` directly.
- `GlobalExceptionHandler` maps SQLSTATE 23505/23503/23514/23P01 to ProblemDetails.
- Health check: `GET /health`. OpenAPI (Development): `/openapi/v1.json`.

## Smoke test

Creates test records. Use a local or throwaway database only.

```bash
cd backend
API_BASE_URL=http://localhost:5257 TEST_EMAIL=<admin email> TEST_PASSWORD='<password>' node verify.js
```
