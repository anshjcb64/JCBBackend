# Logistic System normalized database design

`schema.sql` is a PostgreSQL 16 schema for the Logistic System domain, normalized to BCNF. It creates the `ashpro` schema (44 tables, 10 views) with reference data, and loads into an empty database with:

```bash
createdb ashpro_v2
psql -v ON_ERROR_STOP=1 -d ashpro_v2 -f backend/database/schema.sql
```

It is a target design. The running API still uses the EF Core model in `AshPro.Api/Migrations`; moving the app onto this schema needs a data migration and EF mapping changes (see the last section).

## Key terminology used below

| Term | Meaning in this schema |
| :--- | :--- |
| Superkey | Any column set that uniquely identifies a row. Every PK and UNIQUE constraint is a superkey, and so is any superset of one (e.g. `(vehicle_id, ownership_type_code)`). |
| Candidate key | A minimal superkey. Each table lists its candidate keys below. |
| Primary key | The candidate key chosen as the row identifier. Business tables use a surrogate `uuid`; lookup tables use their natural `code`. |
| Alternate (secondary) key | A candidate key not chosen as PK, enforced with `UNIQUE` or a partial unique index (for soft-deleted or optional columns). |
| Composite key | A key of more than one column, e.g. `attendance_deduction (driver_attendance_id, deduction_type_code)`. |
| Foreign key | A reference to a candidate key. Composite FKs to superkeys enforce cross-column rules (see "Subtype and category integrity"). |

## Keys per table

| Table | Primary key | Alternate / candidate keys | Foreign keys |
| :--- | :--- | :--- | :--- |
| Lookups (`role`, `payment_mode`, `transaction_type`, `vehicle_type`, `vehicle_status`, `ownership_type`, `rent_basis`, `fuel_type`, `document_type`, `contract_type`, `payment_term`, `site_status`, `shift`, `driver_status`, `deduction_type`, `audit_action`, `audit_module`) | `code` (natural) | `label` | — |
| `expense_category` | `expense_category_id` | `(category_group, name)`; superkey `(expense_category_id, category_group)` | — |
| `app_user` | `user_id` | `email` (case-insensitive `citext`) | `role_code` |
| `one_time_code` | `one_time_code_id` | `(user_id, purpose)` while unconsumed | `user_id` |
| `customer` | `customer_id` | `gstin` (when present, live rows) | `payment_term_code` |
| `site` | `site_id` | `(customer_id, lower(site_name))` (live rows) | `customer_id`, `contract_type_code`, `site_status_code` |
| `site_rate` | `site_rate_id` | `(site_id, effective_from)`; no two periods of a site overlap (EXCLUDE) | `site_id` |
| `vehicle` | `vehicle_id` | `registration_number` (live rows); superkey `(vehicle_id, ownership_type_code)` | type, ownership, status codes |
| `vehicle_owner` | `owner_id` | `phone` (when present) | — |
| `rental_contract` | `rental_contract_id` | `(vehicle_id, hired_on)`; no overlapping contracts per vehicle (EXCLUDE) | `(vehicle_id, ownership_type_code)` → `vehicle`, `owner_id`, `rent_basis_code` |
| `vehicle_document` | `vehicle_document_id` | `(vehicle_id, document_type_code, document_number)` | `vehicle_id`, `document_type_code` |
| `driver` | `driver_id` | `upper(license_number)` (when present, live rows) | `assigned_vehicle_id`, `driver_status_code` |
| `driver_bank_account` | `driver_id` (1:1) | `(ifsc, account_number)` | `driver_id` |
| `driver_wage_rate` | `driver_wage_rate_id` | `(driver_id, effective_from)`; no overlapping periods (EXCLUDE) | `driver_id` |
| `driver_attendance` | `driver_attendance_id` | `(driver_id, work_date)` | `driver_id`, `vehicle_id`, `shift_code` |
| `attendance_deduction` | `(driver_attendance_id, deduction_type_code)` (composite) | — | both columns |
| `trip` | `trip_id` | none (several entries per vehicle/day/site are legitimate) | `vehicle_id`, `driver_id`, `site_id`, `shift_code` |
| `money_transaction` | `txn_id` | superkey `(txn_id, transaction_type_code)` | `transaction_type_code`, `payment_mode_code` |
| `customer_receipt`, `driver_advance`, `rental_payment`, `fuel_purchase`, `vehicle_expense`, `official_expense`, `general_expense` | `txn_id` (shared with supertype) | `vehicle_expense`: superkey `(txn_id, vehicle_id)`; `official_expense`: `(authority, receipt_number)` | `(txn_id, transaction_type_code)` → `money_transaction`, plus their own references |
| `customer_receipt_site` | `txn_id` | — | `txn_id` → `customer_receipt`, `site_id` |
| `maintenance_service` | `maintenance_service_id` | `vehicle_expense_txn_id` (when present) | `vehicle_id`; `(vehicle_expense_txn_id, vehicle_id)` → `vehicle_expense` |
| `audit_log` | `audit_log_id` | — | `actor_user_id`, action and module codes |

## How each normal form is met

### 1NF: atomic values, no repeating groups
- `Driver.BankDetails` (one free-text column holding holder, bank, account and IFSC) became the atomic columns of `driver_bank_account`.
- The repeating columns `AdvanceDeduction` and `OtherDeduction` became rows of `attendance_deduction`. New deduction kinds are added as data, not as new columns.
- OTP fields moved from the user row into `one_time_code`, so a user can hold one outstanding code per purpose.
- Every categorical value is a code from a lookup table, and domains (`phone_number`, `gstin_code`, `ifsc_code`, `registration_number`, `money_amount`) validate format and range.
- Business dates are `date`, not timestamps, so "the day" is one atomic value.

### 2NF: no partial dependency on part of a composite key
The tables with composite keys are `attendance_deduction (driver_attendance_id, deduction_type_code)` and the natural candidate keys such as `(driver_id, work_date)` and `(site_id, effective_from)`. Their non-key columns (`amount`, `is_present`, `rate_per_chakkar`) depend on the whole key. Attributes of the driver, site or deduction type live in those parent tables, never beside the partial key.

### 3NF: no transitive dependency
| Old column (EF model) | Transitive dependency | Resolution |
| :--- | :--- | :--- |
| `Trip.CustomerId` | trip → site → customer | Removed; customer comes from `site`. |
| `Trip.ApplicableRate`, `Trip.TotalAmount` | trip → (site, date) → rate; (count, rate) → total | Removed; `v_trip_billing` derives them from immutable `site_rate` periods, which keeps historical rate locking. |
| `DriverAttendance.DailySalary`, `NetPayable`, `ChakkarCount`; `Driver.DailySalary` | attendance → (driver, date) → wage; wage − deductions → net; chakkars already recorded on trips | Wage history in `driver_wage_rate`; `v_attendance_wage` derives wage, deductions, net and chakkars. |
| `FinancialTransaction.Direction` | transaction → type → direction | `transaction_type.direction`. |
| Cash/bank split by `PaymentMode` | mode → settlement account | `payment_mode.settlement_account`. |
| Ledger row copying the source record's date, amount, mode and reference | the same fact stored twice | One `money_transaction` row per movement; source records are its subtypes. |
| `DieselEntry.TotalCost` with `Litres` and `RatePerLitre` | (litres, rate) → cost | Stores litres and amount only; `v_fuel_purchase` derives the rate. |
| `Vehicle.CurrentOdometer` | latest reading of fuel/service records | `v_vehicle_odometer` derives it from `opening_odometer` and the readings. |
| `Vehicle.OwnerName/OwnerPhone` and `RentedVehicle.OwnerName/OwnerPhone` | owner facts repeated per vehicle and contract | `vehicle_owner`, referenced by `rental_contract`. |
| `MaintenanceRecord.Cost` alongside a vehicle expense | the same spend stored twice | `maintenance_service.vehicle_expense_txn_id` links to the expense. |
| `AuditLog.UserName` | actor id → name | Only `actor_user_id` is stored. |
| Customer/site totals | aggregates of trips and receipts | `v_customer_balance`, `v_site_progress`, `v_rental_contract_balance`, `v_liquidity`. |

### BCNF: every determinant is a candidate key
- **Optional receipt site.** In the old model, `CustomerAdvance` and `CustomerPayment` held both `CustomerId` and `SiteId`. Because `site_id → customer_id` and `site_id` is not a key of the receipt, that breaks BCNF. The site allocation now lives in `customer_receipt_site (txn_id → site_id)`, whose only determinant is its key. A trigger checks that the site belongs to the receipt's customer.
- **Period tables.** In `site_rate` and `driver_wage_rate`, `(site_id, effective_from)` determines the rate. It is declared as a candidate key, and the EXCLUDE constraint makes any `(site_id, date)` resolve to exactly one row.
- **Lookups.** In each lookup table, `code` and `label` are both candidate keys, and every other column depends on them.

## Relationship types

| Relationship | Example | Mechanism |
| :--- | :--- | :--- |
| One-to-many | customer → site, site → trip, vehicle → vehicle_document | FK on the "many" side, `ON DELETE RESTRICT` for business data |
| One-to-one | driver → driver_bank_account; maintenance_service → vehicle_expense | Shared PK, or a UNIQUE FK |
| Many-to-many | drivers ↔ vehicles over time (through trip and driver_attendance); attendance ↔ deduction types | Associative tables with their own keys |
| Supertype / subtype (exclusive, total) | money_transaction → customer_receipt / driver_advance / rental_payment / fuel_purchase / vehicle_expense / official_expense / general_expense | Subtype PK = FK to `(txn_id, transaction_type_code)`, CHECK pins the type, and a deferred trigger requires a subtype row by commit |
| Temporal (effective-dated) | site → site_rate, driver → driver_wage_rate, vehicle → rental_contract | EXCLUDE on `daterange` stops overlapping periods |
| Optional | trip has no customer FK; official_expense → vehicle/site | Nullable FK |

## Subtype and category integrity
- A rental contract can only reference a `RENTED` vehicle: the composite FK `(vehicle_id, ownership_type_code)` points at the vehicle superkey, and the contract pins `ownership_type_code = 'RENTED'`.
- A vehicle expense can only use a `VEHICLE` category, and a general expense only a `GENERAL` one. The composite FK `(expense_category_id, category_group)` points at the category superkey.
- A maintenance record's expense must belong to the same vehicle, via the composite FK `(vehicle_expense_txn_id, vehicle_id)`.

## Rules enforced by triggers
| Rule | Trigger |
| :--- | :--- |
| Rate and wage periods are immutable history; only an open period may be closed, once | `guard_effective_period_history` |
| Every trip date has a site rate in effect; every present day has a wage in effect (checked at commit) | `trg_trip_rate_coverage`, `trg_site_rate_coverage`, `trg_attendance_wage_coverage`, `trg_driver_wage_coverage` |
| Every money transaction has exactly one matching detail row | `trg_money_transaction_subtype` |
| Money transactions are never edited or deleted; only cancelled, once | `trg_money_transaction_guard` |
| Audit log is append-only | `trg_audit_log_append_only` |
| A receipt's site belongs to its customer | `trg_customer_receipt_site_customer` |
| `updated_at` is stamped on update | `set_updated_at` |

## Validation performed
The schema was loaded into a scratch database (dropped afterwards). The following checks passed:
- **Accepted as valid:**
  - historical rate locking: a February trip kept ₹500 after the rate changed to ₹600 from March
  - ledger direction and cash/bank pools
  - customer outstanding balance
  - fuel rate derived from amount and litres
  - current odometer
  - attendance net wage
- **Rejected as intended:**
  - editing a historical rate
  - an overlapping rate period
  - a trip with no rate in effect
  - a duplicate email in a different letter case
  - an unknown payment mode
  - a malformed GSTIN
  - a rental contract on an owned vehicle
  - a transaction with no detail row
  - a mismatched subtype
  - a vehicle expense using a general category
  - a receipt pointing at another customer's site
  - editing, deleting, or double-cancelling a transaction
  - a duplicate attendance day
  - updating the audit log

## Supabase and application configuration tables

- `extensions` schema holds `citext`, `btree_gist` and `pgcrypto`; the API connects with `Search Path=ashpro,extensions,public`.
- `app_setting` is a single-row table (boolean PK `app_setting_id`, CHECK allows only `true`) with company name, tagline, contacts, currency, locale, document-expiry warning days, default report range and OTP expiry/length.
- `role.description` stores the text shown for each role.
- `permission` and `role_permission` (composite PK) drive API authorization; changing a grant needs no code change.
- `transaction_type.is_expense` and `site_status.is_open` replace code-side lists of expense types and open statuses.
- Overlap EXCLUDE constraints are `DEFERRABLE INITIALLY DEFERRED`, so closing one period and opening the next can happen in one transaction.
- `anon` and `authenticated` are revoked on schema `ashpro`; only the API (database user from the connection string) can read or write.

## Application status

The API runs entirely on this schema (no EF migrations). Data in the old `ashpro_db` tables was not migrated.

## Version 2 changes

- `attendance_status` (code, label, `pay_fraction`): Full day 1.00, Half day 0.50, Absent 0.00. `driver_attendance.attendance_status_code` replaces `is_present`; `shift_code` is optional. `v_attendance_wage.daily_wage` = wage rate in effect × pay fraction, so a half day earns half. The wage-coverage trigger applies to any paid status.
- `vehicle_expense.description`.
- `officer` (master data, soft delete; candidate key = name within department among live rows) and `officer_payment` (money_transaction subtype `OFFICER_PAYMENT`, optional vehicle). It replaces `official_expense`: the migration creates one officer per authority name and moves each record, keeping its amount, date, mode and reference (receipt number → reference if empty; site name → remarks).
- `schema.sql` is the only database script. It is safe to run any number of times: on a new database it creates everything; on an existing one it adds what is missing, converts older structures (section 11: `is_present` → status, `official_expense` → officer register) and rebuilds functions, triggers and views. Seed rows are inserted only when missing, so edited labels and settings are kept.
