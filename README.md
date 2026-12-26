# AshPro API (ASP.NET Core 10 + Supabase PostgreSQL)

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

Deployed: set `ConnectionStrings__Supabase`, `Jwt__Key`, `Cors__AllowedOrigins__0=https://<frontend-host>`, `Smtp__*`, and serve over HTTPS (the session cookie is `Secure` outside Development).

`appsettings.example.json` lists every option.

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
- `GlobalExceptionHandler` maps SQLSTATE 23505/23503/23514/23P01 to ProblemDetails.
- Health check: `GET /health`. OpenAPI (Development): `/openapi/v1.json`.

## Smoke test

Creates test records. Use a local or throwaway database only.

```bash
cd backend
API_BASE_URL=http://localhost:5257 TEST_EMAIL=<admin email> TEST_PASSWORD='<password>' node verify.js
```
