-- =====================================================================================
-- Logistic System ERP — normalized PostgreSQL 16 schema (1NF → 2NF → 3NF → BCNF)
--
-- Conventions
--   * Every table has a surrogate PRIMARY KEY plus its natural CANDIDATE (alternate) keys as UNIQUE
--     constraints. Key types used per table are documented in backend/database/README.md.
--   * Reference data lives in small lookup tables keyed by a stable code (natural key), never in
--     free-text columns, so every categorical value is an enforced FOREIGN KEY.
--   * Derived values (totals, balances, applicable rates, wages, directions, current odometer)
--     are NOT stored; they are computed by the views at the end of this file.
--   * Business dates use DATE; event instants use TIMESTAMPTZ (UTC).
--   * Soft delete = deleted_at; uniqueness among live rows uses partial UNIQUE indexes.
--
-- Run:  Supabase dashboard → SQL Editor → paste this file → Run
--   or psql -v ON_ERROR_STOP=1 "<supabase-connection-string>" -f schema.sql
--
-- One file for every case, safe to run again at any time:
--   * new database      → creates everything and the reference data;
--   * existing database → adds what is missing, upgrades older structures (section 11) and rebuilds
--                         functions, triggers and views. Existing rows, edited labels and settings are kept.
-- Then run seed_users.sql to create the first accounts.
-- =====================================================================================

BEGIN;

-- Supabase keeps extensions in the "extensions" schema; create it for plain PostgreSQL too.
CREATE SCHEMA IF NOT EXISTS extensions;
CREATE EXTENSION IF NOT EXISTS citext     WITH SCHEMA extensions;  -- case-insensitive email candidate key
CREATE EXTENSION IF NOT EXISTS btree_gist WITH SCHEMA extensions;  -- EXCLUDE constraints mixing "=" and range "&&"
CREATE EXTENSION IF NOT EXISTS pgcrypto   WITH SCHEMA extensions;  -- bcrypt hashing in seed_users.sql

CREATE SCHEMA IF NOT EXISTS ashpro;
SET search_path = ashpro, extensions, public;

-- -------------------------------------------------------------------------------------
-- 1. Domains (atomic, validated value types — 1NF domain integrity)
-- -------------------------------------------------------------------------------------
DO $d$ BEGIN CREATE DOMAIN lookup_code   AS varchar(40)   CHECK (VALUE ~ '^[A-Z][A-Z0-9_]*$'); EXCEPTION WHEN duplicate_object THEN NULL; END $d$;
DO $d$ BEGIN CREATE DOMAIN money_amount  AS numeric(14,2) CHECK (VALUE > 0); EXCEPTION WHEN duplicate_object THEN NULL; END $d$;
DO $d$ BEGIN CREATE DOMAIN non_negative_amount AS numeric(14,2) CHECK (VALUE >= 0); EXCEPTION WHEN duplicate_object THEN NULL; END $d$;
DO $d$ BEGIN CREATE DOMAIN quantity_reading AS numeric(12,2) CHECK (VALUE >= 0); EXCEPTION WHEN duplicate_object THEN NULL; END $d$;
DO $d$ BEGIN CREATE DOMAIN phone_number  AS varchar(16)   CHECK (VALUE ~ '^\+?[0-9]{10,15}$'); EXCEPTION WHEN duplicate_object THEN NULL; END $d$;
DO $d$ BEGIN CREATE DOMAIN email_address AS citext        CHECK (VALUE ~ '^[^@[:space:]]+@[^@[:space:]]+\.[^@[:space:]]+$'); EXCEPTION WHEN duplicate_object THEN NULL; END $d$;
DO $d$ BEGIN CREATE DOMAIN gstin_code    AS varchar(15)   CHECK (VALUE ~ '^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$'); EXCEPTION WHEN duplicate_object THEN NULL; END $d$;
DO $d$ BEGIN CREATE DOMAIN ifsc_code     AS char(11)      CHECK (VALUE ~ '^[A-Z]{4}0[A-Z0-9]{6}$'); EXCEPTION WHEN duplicate_object THEN NULL; END $d$;
DO $d$ BEGIN CREATE DOMAIN registration_number AS varchar(20) CHECK (VALUE ~ '^[A-Z0-9-]{4,20}$'); EXCEPTION WHEN duplicate_object THEN NULL; END $d$;
DO $d$ BEGIN CREATE DOMAIN person_name   AS varchar(120)  CHECK (length(btrim(VALUE)) > 0); EXCEPTION WHEN duplicate_object THEN NULL; END $d$;

-- -------------------------------------------------------------------------------------
-- 2. Lookup (reference) tables — PK = natural code, label = alternate candidate key
-- -------------------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS role               (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, description varchar(200) NOT NULL, sort_order smallint NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS vehicle_type       (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, sort_order smallint NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS vehicle_status     (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, sort_order smallint NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS ownership_type     (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, sort_order smallint NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS rent_basis         (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, sort_order smallint NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS fuel_type          (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, sort_order smallint NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS document_type      (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, sort_order smallint NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS contract_type      (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, sort_order smallint NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS payment_term       (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, sort_order smallint NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS site_status        (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, is_open boolean NOT NULL DEFAULT false, sort_order smallint NOT NULL DEFAULT 0);  -- is_open: work in progress
CREATE TABLE IF NOT EXISTS shift              (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, sort_order smallint NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS driver_status      (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, sort_order smallint NOT NULL DEFAULT 0);
-- pay_fraction: share of the daily wage earned for the day (1 = full day, 0.5 = half day, 0 = absent).
CREATE TABLE IF NOT EXISTS attendance_status  (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE,
                                 pay_fraction numeric(3,2) NOT NULL CHECK (pay_fraction BETWEEN 0 AND 1), sort_order smallint NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS deduction_type     (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, sort_order smallint NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS audit_action       (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, sort_order smallint NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS audit_module       (code lookup_code PRIMARY KEY, label varchar(60) NOT NULL UNIQUE, sort_order smallint NOT NULL DEFAULT 0);

-- Payment mode determines which liquidity pool (cash vs bank) it settles into: code → settlement_account.
CREATE TABLE IF NOT EXISTS payment_mode (
    code               lookup_code PRIMARY KEY,
    label              varchar(60) NOT NULL UNIQUE,
    settlement_account varchar(4)  NOT NULL CHECK (settlement_account IN ('CASH', 'BANK')),
    sort_order         smallint    NOT NULL DEFAULT 0
);

-- Transaction type determines money direction and P&L treatment: code → (direction, is_expense).
-- Stored once here, never per transaction (3NF).
CREATE TABLE IF NOT EXISTS transaction_type (
    code       lookup_code PRIMARY KEY,
    label      varchar(60) NOT NULL UNIQUE,
    direction  varchar(3)  NOT NULL CHECK (direction IN ('IN', 'OUT')),
    is_expense boolean     NOT NULL,
    sort_order smallint    NOT NULL DEFAULT 0,
    CONSTRAINT ck_transaction_type_expense_direction CHECK (NOT is_expense OR direction = 'OUT')
);

-- Capabilities checked by the API; which roles hold them is data (many-to-many), not code.
CREATE TABLE IF NOT EXISTS permission (code lookup_code PRIMARY KEY, label varchar(80) NOT NULL UNIQUE, sort_order smallint NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS role_permission (
    role_code       lookup_code NOT NULL REFERENCES role (code) ON DELETE CASCADE,
    permission_code lookup_code NOT NULL REFERENCES permission (code) ON DELETE CASCADE,
    PRIMARY KEY (role_code, permission_code)
);

-- Expense categories are user-maintainable; (category_group, name) is the natural candidate key.
CREATE TABLE IF NOT EXISTS expense_category (
    expense_category_id smallint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    category_group      varchar(7)   NOT NULL CHECK (category_group IN ('VEHICLE', 'GENERAL')),
    name                varchar(80)  NOT NULL CHECK (length(btrim(name)) > 0),
    is_active           boolean      NOT NULL DEFAULT true,
    CONSTRAINT uq_expense_category_name  UNIQUE (category_group, name),
    -- Superkey exposed so subtype tables can enforce "a vehicle expense uses a VEHICLE category".
    CONSTRAINT uq_expense_category_group UNIQUE (expense_category_id, category_group)
);

-- Organisation-wide settings shown in the UI and used by business rules (single row: the PK can only be TRUE).
CREATE TABLE IF NOT EXISTS app_setting (
    app_setting_id               boolean       PRIMARY KEY DEFAULT true CHECK (app_setting_id),
    company_name                 varchar(120)  NOT NULL CHECK (length(btrim(company_name)) > 0),
    tagline                      varchar(200),
    support_phone                phone_number,
    support_email                email_address,
    dispatch_phone               phone_number,
    operations_email             email_address,
    currency_code                char(3)       NOT NULL DEFAULT 'INR' CHECK (currency_code ~ '^[A-Z]{3}$'),
    locale                       varchar(10)   NOT NULL DEFAULT 'en-IN',
    document_expiry_warning_days smallint      NOT NULL DEFAULT 30 CHECK (document_expiry_warning_days BETWEEN 1 AND 365),
    default_report_range_days    smallint      NOT NULL DEFAULT 30 CHECK (default_report_range_days BETWEEN 1 AND 3650),
    otp_expiry_minutes           smallint      NOT NULL DEFAULT 5 CHECK (otp_expiry_minutes BETWEEN 1 AND 60),
    otp_length                   smallint      NOT NULL DEFAULT 6 CHECK (otp_length BETWEEN 4 AND 10),
    updated_at                   timestamptz
);

-- -------------------------------------------------------------------------------------
-- 3. Identity & access
-- -------------------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS app_user (
    user_id       uuid          PRIMARY KEY DEFAULT gen_random_uuid(),
    email         email_address NOT NULL,
    full_name     person_name   NOT NULL,
    phone         phone_number,
    role_code     lookup_code   NOT NULL REFERENCES role (code),
    password_hash varchar(200),
    is_active     boolean       NOT NULL DEFAULT true,
    created_at    timestamptz   NOT NULL DEFAULT now(),
    updated_at    timestamptz,
    CONSTRAINT uq_app_user_email UNIQUE (email)              -- candidate key (case-insensitive via citext)
);

-- One-time codes depend on the code issuance, not on the user (moved out of the user row for 3NF).
CREATE TABLE IF NOT EXISTS one_time_code (
    one_time_code_id uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id          uuid        NOT NULL REFERENCES app_user (user_id) ON DELETE CASCADE,
    purpose          varchar(14) NOT NULL CHECK (purpose IN ('LOGIN', 'PASSWORD_RESET')),
    code_hash        char(64)    NOT NULL,                    -- SHA-256 hex; plaintext never stored
    expires_at       timestamptz NOT NULL,
    consumed_at      timestamptz,
    created_at       timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT ck_one_time_code_window CHECK (expires_at > created_at),
    CONSTRAINT ck_one_time_code_consumed CHECK (consumed_at IS NULL OR consumed_at >= created_at)
);
-- At most one outstanding code per user and purpose.
CREATE UNIQUE INDEX IF NOT EXISTS uq_one_time_code_open ON one_time_code (user_id, purpose) WHERE consumed_at IS NULL;

-- -------------------------------------------------------------------------------------
-- 4. Clients & sites
-- -------------------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS customer (
    customer_id       uuid          PRIMARY KEY DEFAULT gen_random_uuid(),
    contact_name      person_name   NOT NULL,
    company_name      varchar(150),
    mobile            phone_number  NOT NULL,
    billing_address   varchar(300),
    gstin             gstin_code,
    payment_term_code lookup_code   REFERENCES payment_term (code),
    opening_balance   numeric(14,2) NOT NULL DEFAULT 0 CHECK (opening_balance >= 0),
    notes             varchar(500),
    created_at        timestamptz   NOT NULL DEFAULT now(),
    created_by        uuid          REFERENCES app_user (user_id),
    updated_at        timestamptz,
    updated_by        uuid          REFERENCES app_user (user_id),
    deleted_at        timestamptz
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_customer_gstin ON customer (gstin) WHERE gstin IS NOT NULL AND deleted_at IS NULL;  -- alternate key
CREATE INDEX IF NOT EXISTS ix_customer_mobile ON customer (mobile);

CREATE TABLE IF NOT EXISTS site (
    site_id            uuid          PRIMARY KEY DEFAULT gen_random_uuid(),
    customer_id        uuid          NOT NULL REFERENCES customer (customer_id) ON DELETE RESTRICT,
    site_name          varchar(150)  NOT NULL CHECK (length(btrim(site_name)) > 0),
    location           varchar(200),
    start_date         date,
    expected_end_date  date,
    distance_km        numeric(8,2)  CHECK (distance_km >= 0),
    contract_type_code lookup_code   REFERENCES contract_type (code),
    target_chakkar     integer       NOT NULL DEFAULT 0 CHECK (target_chakkar >= 0),
    site_status_code   lookup_code   NOT NULL DEFAULT 'PENDING' REFERENCES site_status (code),
    notes              varchar(500),
    created_at         timestamptz   NOT NULL DEFAULT now(),
    created_by         uuid          REFERENCES app_user (user_id),
    updated_at         timestamptz,
    updated_by         uuid          REFERENCES app_user (user_id),
    deleted_at         timestamptz,
    CONSTRAINT ck_site_schedule CHECK (expected_end_date IS NULL OR start_date IS NULL OR expected_end_date >= start_date)
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_site_customer_name ON site (customer_id, lower(site_name)) WHERE deleted_at IS NULL;  -- candidate key

-- Rate history. A rate version is immutable; non-overlapping periods make "rate on date" a pure function
-- of (site_id, date), so trips never store a copy of the rate (removes the trip → rate transitive dependency).
CREATE TABLE IF NOT EXISTS site_rate (
    site_rate_id     uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    site_id          uuid         NOT NULL REFERENCES site (site_id) ON DELETE RESTRICT,
    rate_per_chakkar money_amount NOT NULL,
    effective_from   date         NOT NULL,
    effective_to     date,
    notes            varchar(500),
    created_at       timestamptz  NOT NULL DEFAULT now(),
    created_by       uuid         REFERENCES app_user (user_id),
    CONSTRAINT ck_site_rate_period CHECK (effective_to IS NULL OR effective_to >= effective_from),
    CONSTRAINT uq_site_rate_start UNIQUE (site_id, effective_from),                       -- candidate key
    CONSTRAINT ex_site_rate_no_overlap EXCLUDE USING gist (
        site_id WITH =, daterange(effective_from, effective_to, '[]') WITH &&)
        DEFERRABLE INITIALLY DEFERRED  -- lets one transaction close a period and open the next in any statement order
);

-- -------------------------------------------------------------------------------------
-- 5. Fleet
-- -------------------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS vehicle (
    vehicle_id          uuid                PRIMARY KEY DEFAULT gen_random_uuid(),
    registration_number registration_number NOT NULL,
    vehicle_type_code   lookup_code         NOT NULL REFERENCES vehicle_type (code),
    ownership_type_code lookup_code         NOT NULL REFERENCES ownership_type (code),
    model               varchar(120),
    purchase_date       date,
    opening_odometer    quantity_reading    NOT NULL DEFAULT 0,
    vehicle_status_code lookup_code         NOT NULL DEFAULT 'AVAILABLE' REFERENCES vehicle_status (code),
    notes               varchar(500),
    created_at          timestamptz         NOT NULL DEFAULT now(),
    created_by          uuid                REFERENCES app_user (user_id),
    updated_at          timestamptz,
    updated_by          uuid                REFERENCES app_user (user_id),
    deleted_at          timestamptz,
    -- Superkey used by rental_contract to guarantee contracts only exist for RENTED vehicles.
    CONSTRAINT uq_vehicle_ownership UNIQUE (vehicle_id, ownership_type_code)
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_vehicle_registration ON vehicle (registration_number) WHERE deleted_at IS NULL;  -- candidate key

-- Third-party owners (previously duplicated on both Vehicle and RentedVehicle).
CREATE TABLE IF NOT EXISTS vehicle_owner (
    owner_id   uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    full_name  person_name  NOT NULL,
    phone      phone_number,
    address    varchar(300),
    created_at timestamptz  NOT NULL DEFAULT now(),
    created_by uuid         REFERENCES app_user (user_id),
    updated_at timestamptz,
    updated_by uuid         REFERENCES app_user (user_id)
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_vehicle_owner_phone ON vehicle_owner (phone) WHERE phone IS NOT NULL;  -- alternate key

CREATE TABLE IF NOT EXISTS rental_contract (
    rental_contract_id  uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    vehicle_id          uuid         NOT NULL,
    ownership_type_code lookup_code  NOT NULL DEFAULT 'RENTED' CHECK (ownership_type_code = 'RENTED'),
    owner_id            uuid         NOT NULL REFERENCES vehicle_owner (owner_id) ON DELETE RESTRICT,
    rent_basis_code     lookup_code  NOT NULL REFERENCES rent_basis (code),
    rent_rate           money_amount NOT NULL,
    hired_on            date         NOT NULL,
    released_on         date,
    notes               varchar(500),
    created_at          timestamptz  NOT NULL DEFAULT now(),
    created_by          uuid         REFERENCES app_user (user_id),
    updated_at          timestamptz,
    updated_by          uuid         REFERENCES app_user (user_id),
    CONSTRAINT fk_rental_contract_rented_vehicle FOREIGN KEY (vehicle_id, ownership_type_code)
        REFERENCES vehicle (vehicle_id, ownership_type_code) ON UPDATE RESTRICT ON DELETE RESTRICT,
    CONSTRAINT ck_rental_contract_period CHECK (released_on IS NULL OR released_on >= hired_on),
    CONSTRAINT uq_rental_contract_start UNIQUE (vehicle_id, hired_on),                    -- candidate key
    CONSTRAINT ex_rental_contract_no_overlap EXCLUDE USING gist (
        vehicle_id WITH =, daterange(hired_on, released_on, '[]') WITH &&)
        DEFERRABLE INITIALLY DEFERRED  -- lets one transaction close a period and open the next in any statement order
);

CREATE TABLE IF NOT EXISTS vehicle_document (
    vehicle_document_id uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    vehicle_id          uuid         NOT NULL REFERENCES vehicle (vehicle_id) ON DELETE RESTRICT,
    document_type_code  lookup_code  NOT NULL REFERENCES document_type (code),
    document_number     varchar(100) NOT NULL,
    issue_date          date,
    expiry_date         date,
    notes               varchar(500),
    created_at          timestamptz  NOT NULL DEFAULT now(),
    created_by          uuid         REFERENCES app_user (user_id),
    updated_at          timestamptz,
    updated_by          uuid         REFERENCES app_user (user_id),
    CONSTRAINT ck_vehicle_document_validity CHECK (expiry_date IS NULL OR issue_date IS NULL OR expiry_date >= issue_date),
    CONSTRAINT uq_vehicle_document UNIQUE (vehicle_id, document_type_code, document_number)  -- candidate key
);
CREATE INDEX IF NOT EXISTS ix_vehicle_document_expiry ON vehicle_document (expiry_date) WHERE expiry_date IS NOT NULL;

-- -------------------------------------------------------------------------------------
-- 6. Crew
-- -------------------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS driver (
    driver_id           uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    full_name           person_name  NOT NULL,
    mobile              phone_number NOT NULL,
    joining_date        date,
    license_number      varchar(30),
    license_expiry      date,
    address             varchar(300),
    upi_id              varchar(120) CHECK (upi_id ~ '^[A-Za-z0-9._-]{2,}@[A-Za-z]{2,}$'),
    assigned_vehicle_id uuid         REFERENCES vehicle (vehicle_id) ON DELETE SET NULL,
    driver_status_code  lookup_code  NOT NULL DEFAULT 'ACTIVE' REFERENCES driver_status (code),
    notes               varchar(500),
    created_at          timestamptz  NOT NULL DEFAULT now(),
    created_by          uuid         REFERENCES app_user (user_id),
    updated_at          timestamptz,
    updated_by          uuid         REFERENCES app_user (user_id),
    deleted_at          timestamptz
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_driver_license ON driver (upper(license_number)) WHERE license_number IS NOT NULL AND deleted_at IS NULL;  -- alternate key
CREATE INDEX IF NOT EXISTS ix_driver_mobile ON driver (mobile);

-- The old free-text "BankDetails" held several facts in one column (violates 1NF); split into atomic attributes. 1:1 with driver.
CREATE TABLE IF NOT EXISTS driver_bank_account (
    driver_id      uuid         PRIMARY KEY REFERENCES driver (driver_id) ON DELETE CASCADE,
    account_holder person_name  NOT NULL,
    bank_name      varchar(120) NOT NULL,
    account_number varchar(18)  NOT NULL CHECK (account_number ~ '^[0-9]{9,18}$'),
    ifsc           ifsc_code    NOT NULL,
    updated_at     timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT uq_driver_bank_account UNIQUE (ifsc, account_number)                     -- candidate key
);

-- Wage history (same pattern as site_rate): attendance wages are derived, not copied.
CREATE TABLE IF NOT EXISTS driver_wage_rate (
    driver_wage_rate_id uuid                PRIMARY KEY DEFAULT gen_random_uuid(),
    driver_id           uuid                NOT NULL REFERENCES driver (driver_id) ON DELETE RESTRICT,
    daily_wage          non_negative_amount NOT NULL,
    effective_from      date                NOT NULL,
    effective_to        date,
    created_at          timestamptz         NOT NULL DEFAULT now(),
    created_by          uuid                REFERENCES app_user (user_id),
    CONSTRAINT ck_driver_wage_period CHECK (effective_to IS NULL OR effective_to >= effective_from),
    CONSTRAINT uq_driver_wage_start UNIQUE (driver_id, effective_from),                  -- candidate key
    CONSTRAINT ex_driver_wage_no_overlap EXCLUDE USING gist (
        driver_id WITH =, daterange(effective_from, effective_to, '[]') WITH &&)
        DEFERRABLE INITIALLY DEFERRED  -- lets one transaction close a period and open the next in any statement order
);

CREATE TABLE IF NOT EXISTS driver_attendance (
    driver_attendance_id uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    driver_id            uuid         NOT NULL REFERENCES driver (driver_id) ON DELETE RESTRICT,
    work_date            date         NOT NULL,
    attendance_status_code lookup_code NOT NULL REFERENCES attendance_status (code),
    vehicle_id           uuid         REFERENCES vehicle (vehicle_id) ON DELETE RESTRICT,
    shift_code           lookup_code  REFERENCES shift (code),
    remarks              varchar(500),
    created_at           timestamptz  NOT NULL DEFAULT now(),
    created_by           uuid         REFERENCES app_user (user_id),
    updated_at           timestamptz,
    updated_by           uuid         REFERENCES app_user (user_id),
    CONSTRAINT uq_driver_attendance_day UNIQUE (driver_id, work_date)                    -- candidate key
);

-- Deductions as rows instead of repeating columns (AdvanceDeduction, OtherDeduction). Composite PRIMARY KEY.
CREATE TABLE IF NOT EXISTS attendance_deduction (
    driver_attendance_id uuid         NOT NULL REFERENCES driver_attendance (driver_attendance_id) ON DELETE CASCADE,
    deduction_type_code  lookup_code  NOT NULL REFERENCES deduction_type (code),
    amount               money_amount NOT NULL,
    PRIMARY KEY (driver_attendance_id, deduction_type_code)
);

-- -------------------------------------------------------------------------------------
-- 7. Operations
-- -------------------------------------------------------------------------------------
-- Customer is reached through site (site_id → customer_id), so it is not repeated here (3NF).
-- Applicable rate and amount are derived through site_rate (see v_trip_billing).
CREATE TABLE IF NOT EXISTS trip (
    trip_id             uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    trip_date           date         NOT NULL,
    shift_code          lookup_code  NOT NULL REFERENCES shift (code),
    vehicle_id          uuid         NOT NULL REFERENCES vehicle (vehicle_id) ON DELETE RESTRICT,
    driver_id           uuid         NOT NULL REFERENCES driver (driver_id) ON DELETE RESTRICT,
    site_id             uuid         NOT NULL REFERENCES site (site_id) ON DELETE RESTRICT,
    chakkar_count       integer      NOT NULL CHECK (chakkar_count BETWEEN 1 AND 10000),
    notes               varchar(500),
    cancelled_at        timestamptz,
    cancelled_by        uuid         REFERENCES app_user (user_id),
    cancellation_reason varchar(500),
    created_at          timestamptz  NOT NULL DEFAULT now(),
    created_by          uuid         REFERENCES app_user (user_id),
    updated_at          timestamptz,
    updated_by          uuid         REFERENCES app_user (user_id),
    CONSTRAINT ck_trip_cancellation CHECK (
        (cancelled_at IS NULL AND cancellation_reason IS NULL AND cancelled_by IS NULL)
        OR (cancelled_at IS NOT NULL AND length(btrim(cancellation_reason)) >= 3))
);
CREATE INDEX IF NOT EXISTS ix_trip_site_date    ON trip (site_id, trip_date);
CREATE INDEX IF NOT EXISTS ix_trip_vehicle_date ON trip (vehicle_id, trip_date);
CREATE INDEX IF NOT EXISTS ix_trip_driver_date  ON trip (driver_id, trip_date);

-- -------------------------------------------------------------------------------------
-- 8. Money movements — supertype / exclusive subtypes (class-table inheritance)
--    Date, amount, payment mode and reference exist exactly once, in money_transaction.
--    Each subtype's PK is also an FK to (txn_id, transaction_type_code) of the supertype, and its
--    transaction_type_code is pinned by CHECK, so a transaction belongs to exactly one subtype.
-- -------------------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS money_transaction (
    txn_id                uuid         PRIMARY KEY DEFAULT gen_random_uuid(),
    transaction_type_code lookup_code  NOT NULL REFERENCES transaction_type (code),
    txn_date              date         NOT NULL,
    amount                money_amount NOT NULL,
    payment_mode_code     lookup_code  NOT NULL REFERENCES payment_mode (code),
    reference_number      varchar(100),
    remarks               varchar(500),
    cancelled_at          timestamptz,
    cancelled_by          uuid         REFERENCES app_user (user_id),
    cancellation_reason   varchar(500),
    created_at            timestamptz  NOT NULL DEFAULT now(),
    created_by            uuid         REFERENCES app_user (user_id),
    CONSTRAINT uq_money_transaction_type UNIQUE (txn_id, transaction_type_code),        -- superkey for subtype FKs
    CONSTRAINT ck_money_transaction_cancellation CHECK (
        (cancelled_at IS NULL AND cancellation_reason IS NULL AND cancelled_by IS NULL)
        OR (cancelled_at IS NOT NULL AND length(btrim(cancellation_reason)) >= 3))
);
CREATE INDEX IF NOT EXISTS ix_money_transaction_date ON money_transaction (txn_date DESC);
CREATE INDEX IF NOT EXISTS ix_money_transaction_reference ON money_transaction (reference_number) WHERE reference_number IS NOT NULL;

-- Advances and payments share every attribute; the transaction type distinguishes them.
CREATE TABLE IF NOT EXISTS customer_receipt (
    txn_id                uuid        PRIMARY KEY,
    transaction_type_code lookup_code NOT NULL CHECK (transaction_type_code IN ('CUSTOMER_ADVANCE', 'CUSTOMER_PAYMENT')),
    customer_id           uuid        NOT NULL REFERENCES customer (customer_id) ON DELETE RESTRICT,
    FOREIGN KEY (txn_id, transaction_type_code) REFERENCES money_transaction (txn_id, transaction_type_code) ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ix_customer_receipt_customer ON customer_receipt (customer_id);

-- Optional site allocation kept in its own relation so site_id → customer_id never lives beside a
-- non-superkey determinant (BCNF). A trigger guarantees the site belongs to the receipt's customer.
CREATE TABLE IF NOT EXISTS customer_receipt_site (
    txn_id  uuid PRIMARY KEY REFERENCES customer_receipt (txn_id) ON DELETE CASCADE,
    site_id uuid NOT NULL REFERENCES site (site_id) ON DELETE RESTRICT
);

CREATE TABLE IF NOT EXISTS driver_advance (
    txn_id                uuid         PRIMARY KEY,
    transaction_type_code lookup_code  NOT NULL DEFAULT 'DRIVER_ADVANCE' CHECK (transaction_type_code = 'DRIVER_ADVANCE'),
    driver_id             uuid         NOT NULL REFERENCES driver (driver_id) ON DELETE RESTRICT,
    reason                varchar(200),
    FOREIGN KEY (txn_id, transaction_type_code) REFERENCES money_transaction (txn_id, transaction_type_code) ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ix_driver_advance_driver ON driver_advance (driver_id);

CREATE TABLE IF NOT EXISTS rental_payment (
    txn_id                uuid        PRIMARY KEY,
    transaction_type_code lookup_code NOT NULL DEFAULT 'RENTAL_PAYMENT' CHECK (transaction_type_code = 'RENTAL_PAYMENT'),
    rental_contract_id    uuid        NOT NULL REFERENCES rental_contract (rental_contract_id) ON DELETE RESTRICT,
    FOREIGN KEY (txn_id, transaction_type_code) REFERENCES money_transaction (txn_id, transaction_type_code) ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ix_rental_payment_contract ON rental_payment (rental_contract_id);

-- Rate per litre is derived (amount / litres), so only litres is stored.
CREATE TABLE IF NOT EXISTS fuel_purchase (
    txn_id                uuid             PRIMARY KEY,
    transaction_type_code lookup_code      NOT NULL DEFAULT 'FUEL_PURCHASE' CHECK (transaction_type_code = 'FUEL_PURCHASE'),
    vehicle_id            uuid             NOT NULL REFERENCES vehicle (vehicle_id) ON DELETE RESTRICT,
    driver_id             uuid             REFERENCES driver (driver_id) ON DELETE RESTRICT,
    fuel_type_code        lookup_code      NOT NULL REFERENCES fuel_type (code),
    litres                numeric(10,3)    NOT NULL CHECK (litres > 0),
    odometer_reading      quantity_reading,
    vendor                varchar(150),
    FOREIGN KEY (txn_id, transaction_type_code) REFERENCES money_transaction (txn_id, transaction_type_code) ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ix_fuel_purchase_vehicle ON fuel_purchase (vehicle_id);

CREATE TABLE IF NOT EXISTS vehicle_expense (
    txn_id                uuid        PRIMARY KEY,
    transaction_type_code lookup_code NOT NULL DEFAULT 'VEHICLE_EXPENSE' CHECK (transaction_type_code = 'VEHICLE_EXPENSE'),
    vehicle_id            uuid        NOT NULL REFERENCES vehicle (vehicle_id) ON DELETE RESTRICT,
    expense_category_id   smallint    NOT NULL,
    category_group        varchar(7)  NOT NULL DEFAULT 'VEHICLE' CHECK (category_group = 'VEHICLE'),
    description           varchar(300),
    vendor                varchar(150),
    FOREIGN KEY (txn_id, transaction_type_code) REFERENCES money_transaction (txn_id, transaction_type_code) ON DELETE CASCADE,
    FOREIGN KEY (expense_category_id, category_group) REFERENCES expense_category (expense_category_id, category_group),
    CONSTRAINT uq_vehicle_expense_vehicle UNIQUE (txn_id, vehicle_id)                   -- superkey for maintenance link
);
CREATE INDEX IF NOT EXISTS ix_vehicle_expense_vehicle ON vehicle_expense (vehicle_id);

-- Officers (government or external officials) who are paid money. Master data, soft-deleted like drivers.
CREATE TABLE IF NOT EXISTS officer (
    officer_id   uuid          PRIMARY KEY DEFAULT gen_random_uuid(),
    full_name    person_name   NOT NULL,
    designation  varchar(120),
    department   varchar(120),
    phone        phone_number,
    notes        varchar(500),
    created_at   timestamptz   NOT NULL DEFAULT now(),
    created_by   uuid          REFERENCES app_user (user_id),
    updated_at   timestamptz,
    updated_by   uuid          REFERENCES app_user (user_id),
    deleted_at   timestamptz
);
-- Candidate key among live rows: one officer per name within a department.
CREATE UNIQUE INDEX IF NOT EXISTS uq_officer_name_department ON officer (lower(full_name), lower(COALESCE(department, ''))) WHERE deleted_at IS NULL;

-- Money given to an officer. Optional vehicle link keeps vehicle-wise cost reports complete.
CREATE TABLE IF NOT EXISTS officer_payment (
    txn_id                uuid         PRIMARY KEY,
    transaction_type_code lookup_code  NOT NULL DEFAULT 'OFFICER_PAYMENT' CHECK (transaction_type_code = 'OFFICER_PAYMENT'),
    officer_id            uuid         NOT NULL REFERENCES officer (officer_id) ON DELETE RESTRICT,
    purpose               varchar(250) NOT NULL CHECK (length(btrim(purpose)) > 0),
    vehicle_id            uuid         REFERENCES vehicle (vehicle_id) ON DELETE RESTRICT,
    FOREIGN KEY (txn_id, transaction_type_code) REFERENCES money_transaction (txn_id, transaction_type_code) ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ix_officer_payment_officer ON officer_payment (officer_id);

CREATE TABLE IF NOT EXISTS general_expense (
    txn_id                uuid         PRIMARY KEY,
    transaction_type_code lookup_code  NOT NULL DEFAULT 'GENERAL_EXPENSE' CHECK (transaction_type_code = 'GENERAL_EXPENSE'),
    expense_category_id   smallint     NOT NULL,
    category_group        varchar(7)   NOT NULL DEFAULT 'GENERAL' CHECK (category_group = 'GENERAL'),
    description           varchar(300),
    FOREIGN KEY (txn_id, transaction_type_code) REFERENCES money_transaction (txn_id, transaction_type_code) ON DELETE CASCADE,
    FOREIGN KEY (expense_category_id, category_group) REFERENCES expense_category (expense_category_id, category_group)
);

-- Maintenance cost is not stored twice: a paid service links to its vehicle_expense (same vehicle enforced by composite FK).
CREATE TABLE IF NOT EXISTS maintenance_service (
    maintenance_service_id uuid             PRIMARY KEY DEFAULT gen_random_uuid(),
    vehicle_id             uuid             NOT NULL REFERENCES vehicle (vehicle_id) ON DELETE RESTRICT,
    maintenance_type       varchar(60)      NOT NULL CHECK (length(btrim(maintenance_type)) > 0),
    service_date           date             NOT NULL,
    service_odometer       quantity_reading,
    next_service_date      date,
    next_service_odometer  quantity_reading,
    description            varchar(500),
    vehicle_expense_txn_id uuid             UNIQUE,
    created_at             timestamptz      NOT NULL DEFAULT now(),
    created_by             uuid             REFERENCES app_user (user_id),
    updated_at             timestamptz,
    updated_by             uuid             REFERENCES app_user (user_id),
    FOREIGN KEY (vehicle_expense_txn_id, vehicle_id) REFERENCES vehicle_expense (txn_id, vehicle_id) ON DELETE RESTRICT,
    CONSTRAINT ck_maintenance_next_date CHECK (next_service_date IS NULL OR next_service_date >= service_date),
    CONSTRAINT ck_maintenance_next_odometer CHECK (
        next_service_odometer IS NULL OR service_odometer IS NULL OR next_service_odometer >= service_odometer)
);
CREATE INDEX IF NOT EXISTS ix_maintenance_vehicle_date ON maintenance_service (vehicle_id, service_date DESC);

-- -------------------------------------------------------------------------------------
-- 9. Audit trail (append-only)
-- -------------------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS audit_log (
    audit_log_id      bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    occurred_at       timestamptz NOT NULL DEFAULT now(),
    actor_user_id     uuid        REFERENCES app_user (user_id) ON DELETE SET NULL,
    audit_action_code lookup_code NOT NULL REFERENCES audit_action (code),
    audit_module_code lookup_code NOT NULL REFERENCES audit_module (code),
    record_id         uuid,
    old_value         jsonb,
    new_value         jsonb,
    ip_address        inet
);
CREATE INDEX IF NOT EXISTS ix_audit_log_module_time ON audit_log (audit_module_code, occurred_at DESC);
CREATE INDEX IF NOT EXISTS ix_audit_log_record ON audit_log (record_id) WHERE record_id IS NOT NULL;

-- =====================================================================================
-- 10. Reference data (codes are stable identifiers; labels are what the UI shows)
-- =====================================================================================
INSERT INTO app_setting (company_name, tagline) VALUES ('Logistic System', 'Vehicles & Logistics ERP')
ON CONFLICT DO NOTHING;

INSERT INTO role (code, label, description, sort_order) VALUES
    ('SUPER_ADMIN', 'Super Admin', 'Full control, including assigning Super Admins.', 1),
    ('ADMIN',       'Admin',       'Master data, voiding records, users, audit, finance and reports.', 2),
    ('MANAGER',     'Manager',     'Daily operations: trips, attendance, fuel, expenses and receipts.', 3),
    ('ACCOUNTANT',  'Accountant',  'Ledger, reports, payouts, plus daily operational entries.', 4),
    ('SUPERVISOR',  'Supervisor',  'Site chakkar logging and driver attendance.', 5),
    ('VIEWER',      'Viewer',      'Read-only access to operational screens.', 6)
ON CONFLICT DO NOTHING;

INSERT INTO payment_mode (code, label, settlement_account, sort_order) VALUES
    ('CASH', 'Cash', 'CASH', 1), ('UPI', 'UPI', 'BANK', 2), ('BANK', 'Bank', 'BANK', 3),
    ('CHEQUE', 'Cheque', 'BANK', 4), ('OTHER', 'Other', 'BANK', 5)
ON CONFLICT DO NOTHING;

INSERT INTO transaction_type (code, label, direction, is_expense, sort_order) VALUES
    ('CUSTOMER_ADVANCE', 'Customer advance', 'IN', false, 1), ('CUSTOMER_PAYMENT', 'Customer payment', 'IN', false, 2),
    ('DRIVER_ADVANCE', 'Driver advance', 'OUT', false, 3), ('RENTAL_PAYMENT', 'Rented vehicle payment', 'OUT', true, 4),
    ('FUEL_PURCHASE', 'Fuel purchase', 'OUT', true, 5), ('VEHICLE_EXPENSE', 'Vehicle expense', 'OUT', true, 6),
    ('OFFICER_PAYMENT', 'Officer payment', 'OUT', true, 7), ('GENERAL_EXPENSE', 'General expense', 'OUT', true, 8)
ON CONFLICT DO NOTHING;

INSERT INTO permission (code, label, sort_order) VALUES
    ('DATA_READ',          'View operational data', 1),
    ('OPERATIONS_WRITE',   'Record trips, attendance, fuel, expenses, officer payments and receipts', 2),
    ('MASTER_DATA_MANAGE', 'Create, edit and archive vehicles, drivers, officers, customers, sites and rates', 3),
    ('RECORDS_VOID',       'Cancel trips and money transactions', 4),
    ('FINANCE_VIEW',       'View ledger, dashboards and reports', 5),
    ('FINANCE_POST',       'Record rented-vehicle owner payouts', 6),
    ('USERS_MANAGE',       'Create and deactivate staff accounts', 7),
    ('AUDIT_VIEW',         'View the audit trail', 8),
    ('SETTINGS_MANAGE',    'Edit organisation settings and expense categories', 9),
    ('SUPER_ADMIN_MANAGE', 'Assign or manage Super Admin accounts', 10)
ON CONFLICT DO NOTHING;

INSERT INTO role_permission (role_code, permission_code)
SELECT 'SUPER_ADMIN', code FROM permission
UNION ALL SELECT 'ADMIN', unnest(ARRAY['DATA_READ', 'OPERATIONS_WRITE', 'MASTER_DATA_MANAGE', 'RECORDS_VOID', 'FINANCE_VIEW', 'FINANCE_POST', 'USERS_MANAGE', 'AUDIT_VIEW', 'SETTINGS_MANAGE'])
UNION ALL SELECT 'MANAGER', unnest(ARRAY['DATA_READ', 'OPERATIONS_WRITE'])
UNION ALL SELECT 'ACCOUNTANT', unnest(ARRAY['DATA_READ', 'OPERATIONS_WRITE', 'FINANCE_VIEW', 'FINANCE_POST'])
UNION ALL SELECT 'SUPERVISOR', unnest(ARRAY['DATA_READ', 'OPERATIONS_WRITE'])
UNION ALL SELECT 'VIEWER', 'DATA_READ'
ON CONFLICT DO NOTHING;

INSERT INTO vehicle_type   (code, label, sort_order) VALUES ('TRACTOR', 'Tractor', 1), ('JCB', 'JCB', 2), ('TRUCK', 'Truck', 3), ('OTHER', 'Other', 4)
ON CONFLICT DO NOTHING;
INSERT INTO vehicle_status (code, label, sort_order) VALUES ('AVAILABLE', 'Available', 1), ('WORKING', 'Working', 2), ('MAINTENANCE', 'Maintenance', 3), ('INACTIVE', 'Inactive', 4)
ON CONFLICT DO NOTHING;
INSERT INTO ownership_type (code, label, sort_order) VALUES ('OWN', 'Own', 1), ('RENTED', 'Rented', 2)
ON CONFLICT DO NOTHING;
INSERT INTO rent_basis     (code, label, sort_order) VALUES ('DAILY', 'Daily', 1), ('PER_CHAKKAR', 'Per Chakkar', 2), ('MONTHLY', 'Monthly', 3)
ON CONFLICT DO NOTHING;
INSERT INTO fuel_type      (code, label, sort_order) VALUES ('DIESEL', 'Diesel', 1), ('PETROL', 'Petrol', 2), ('CNG', 'CNG', 3)
ON CONFLICT DO NOTHING;
INSERT INTO document_type  (code, label, sort_order) VALUES ('RC', 'RC', 1), ('INSURANCE', 'Insurance', 2), ('FITNESS', 'Fitness', 3), ('POLLUTION', 'Pollution', 4), ('PERMIT', 'Permit', 5)
ON CONFLICT DO NOTHING;
INSERT INTO contract_type  (code, label, sort_order) VALUES ('PER_CHAKKAR', 'Per Chakkar', 1), ('HOURLY', 'Hourly Basis', 2), ('LUMP_SUM', 'Fixed Lump Sum', 3)
ON CONFLICT DO NOTHING;
INSERT INTO payment_term   (code, label, sort_order) VALUES
    ('PER_CHAKKAR_IMMEDIATE', 'Per Chakkar - Immediate', 1), ('PER_CHAKKAR_WEEKLY', 'Per Chakkar - Weekly', 2),
    ('PER_CHAKKAR_15_DAYS', 'Per Chakkar - 15 Days', 3), ('MONTHLY_BILLING', 'Monthly Contract Billing', 4)
ON CONFLICT DO NOTHING;
INSERT INTO site_status    (code, label, is_open, sort_order) VALUES ('PENDING', 'Pending', false, 1), ('RUNNING', 'Running', true, 2), ('ON_HOLD', 'On Hold', true, 3), ('COMPLETED', 'Completed', false, 4), ('CANCELLED', 'Cancelled', false, 5)
ON CONFLICT DO NOTHING;
INSERT INTO shift          (code, label, sort_order) VALUES ('DAY', 'Day', 1), ('NIGHT', 'Night', 2)
ON CONFLICT DO NOTHING;
INSERT INTO driver_status  (code, label, sort_order) VALUES ('ACTIVE', 'Active', 1), ('INACTIVE', 'Inactive', 2)
ON CONFLICT DO NOTHING;
INSERT INTO attendance_status (code, label, pay_fraction, sort_order) VALUES ('FULL_DAY', 'Full day', 1.00, 1), ('HALF_DAY', 'Half day', 0.50, 2), ('ABSENT', 'Absent', 0.00, 3)
ON CONFLICT DO NOTHING;
INSERT INTO deduction_type (code, label, sort_order) VALUES ('ADVANCE_RECOVERY', 'Advance recovery', 1), ('OTHER', 'Other deduction', 2)
ON CONFLICT DO NOTHING;
INSERT INTO audit_action   (code, label, sort_order) VALUES ('CREATE', 'Create', 1), ('UPDATE', 'Update', 2), ('DELETE', 'Delete', 3), ('CANCEL', 'Cancel', 4), ('STATUS_CHANGE', 'Status change', 5)
ON CONFLICT DO NOTHING;
INSERT INTO audit_module   (code, label, sort_order) VALUES
    ('VEHICLE', 'Vehicle', 1), ('VEHICLE_DOCUMENT', 'Vehicle document', 2), ('RENTAL_CONTRACT', 'Rental contract', 3),
    ('DRIVER', 'Driver', 4), ('DRIVER_ATTENDANCE', 'Driver attendance', 5), ('CUSTOMER', 'Customer', 6),
    ('SITE', 'Site', 7), ('SITE_RATE', 'Site rate', 8), ('TRIP', 'Trip', 9), ('MAINTENANCE', 'Maintenance', 10),
    ('MONEY_TRANSACTION', 'Money transaction', 11), ('USER', 'User', 12), ('SETTINGS', 'Settings', 13), ('OFFICER', 'Officer', 14)
ON CONFLICT DO NOTHING;

INSERT INTO expense_category (category_group, name)
SELECT 'VEHICLE', unnest(ARRAY['Repair', 'Tyre', 'Engine Oil', 'Service', 'Puncture', 'Battery',
                               'Insurance', 'Permit', 'Pollution', 'Fitness', 'Cleaning', 'Other'])
UNION ALL
SELECT 'GENERAL', unnest(ARRAY['Office Rent', 'Electricity', 'Mobile', 'Internet', 'Staff Salary',
                               'Stationery', 'Food', 'Travel', 'Bank Charges', 'Maintenance', 'Other'])
ON CONFLICT DO NOTHING;

-- =====================================================================================
-- 11. Upgrade a database created by an earlier version of this file
--     Every step checks whether it is needed, so on a new database nothing happens here.
-- =====================================================================================
-- Views and the attendance wage trigger are rebuilt in sections 12–13; drop them so columns can change.
DROP VIEW IF EXISTS v_liquidity, v_ledger, v_customer_balance, v_site_progress, v_trip_billing, v_vehicle_odometer,
                    v_fuel_purchase, v_rental_contract_balance, v_attendance_wage, v_driver_current_wage CASCADE;
DROP TRIGGER IF EXISTS trg_attendance_wage_coverage ON driver_attendance;

-- Attendance: Full day / Half day / Absent replaces the present/absent flag.
ALTER TABLE driver_attendance ADD COLUMN IF NOT EXISTS attendance_status_code lookup_code REFERENCES attendance_status (code);
DO $upgrade$
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.columns
               WHERE table_schema = 'ashpro' AND table_name = 'driver_attendance' AND column_name = 'is_present') THEN
        -- Present → Full day, absent → Absent. updated_at is left untouched.
        ALTER TABLE driver_attendance DISABLE TRIGGER trg_driver_attendance_updated_at;
        UPDATE driver_attendance
        SET attendance_status_code = CASE WHEN is_present THEN 'FULL_DAY' ELSE 'ABSENT' END
        WHERE attendance_status_code IS NULL;
        ALTER TABLE driver_attendance ENABLE TRIGGER trg_driver_attendance_updated_at;
        ALTER TABLE driver_attendance DROP COLUMN is_present;
    END IF;
END $upgrade$;
ALTER TABLE driver_attendance ALTER COLUMN attendance_status_code SET NOT NULL;
ALTER TABLE driver_attendance ALTER COLUMN shift_code DROP NOT NULL;   -- an absent day has no shift

-- Vehicle expenses: description.
ALTER TABLE vehicle_expense ADD COLUMN IF NOT EXISTS description varchar(300);

-- Officer register replaces official_expense: one officer per authority name, each record moved with its
-- amount, date, payment mode and reference (receipt number → reference when empty, site name → remarks).
DO $upgrade$
BEGIN
    IF to_regclass('ashpro.official_expense') IS NOT NULL THEN
        INSERT INTO officer (full_name)
        SELECT DISTINCT btrim(oe.authority)
        FROM official_expense oe
        WHERE NOT EXISTS (SELECT 1 FROM officer o
                          WHERE lower(o.full_name) = lower(btrim(oe.authority)) AND o.department IS NULL AND o.deleted_at IS NULL);

        CREATE TEMP TABLE moved_official ON COMMIT DROP AS
        SELECT oe.txn_id, btrim(oe.authority) AS authority, oe.purpose, oe.receipt_number, oe.vehicle_id, s.site_name
        FROM official_expense oe
        LEFT JOIN site s ON s.site_id = oe.site_id;

        -- Money transactions are immutable; the guard is lifted only for this one-time re-typing.
        ALTER TABLE money_transaction DISABLE TRIGGER trg_money_transaction_guard;
        DELETE FROM official_expense;
        UPDATE money_transaction m
        SET transaction_type_code = 'OFFICER_PAYMENT',
            reference_number = COALESCE(m.reference_number, mo.receipt_number),
            remarks = CASE WHEN mo.site_name IS NULL THEN m.remarks
                           ELSE left(concat_ws(' · ', m.remarks, 'Site: ' || mo.site_name), 500) END
        FROM moved_official mo
        WHERE m.txn_id = mo.txn_id;
        ALTER TABLE money_transaction ENABLE TRIGGER trg_money_transaction_guard;

        INSERT INTO officer_payment (txn_id, officer_id, purpose, vehicle_id)
        SELECT mo.txn_id, o.officer_id, mo.purpose, mo.vehicle_id
        FROM moved_official mo
        JOIN officer o ON lower(o.full_name) = lower(mo.authority) AND o.department IS NULL AND o.deleted_at IS NULL;

        DROP TABLE official_expense;
    END IF;
END $upgrade$;
DELETE FROM transaction_type t WHERE t.code = 'OFFICIAL_EXPENSE'
    AND NOT EXISTS (SELECT 1 FROM money_transaction m WHERE m.transaction_type_code = t.code);

-- Permission descriptions now mention officers (only replaced if still the old default text).
UPDATE permission SET label = 'Record trips, attendance, fuel, expenses, officer payments and receipts'
WHERE code = 'OPERATIONS_WRITE' AND label = 'Record trips, attendance, fuel, expenses and receipts';
UPDATE permission SET label = 'Create, edit and archive vehicles, drivers, officers, customers, sites and rates'
WHERE code = 'MASTER_DATA_MANAGE' AND label = 'Create, edit and archive vehicles, drivers, customers, sites and rates';

-- =====================================================================================
-- 12. Integrity triggers for rules a declarative constraint cannot express
-- =====================================================================================

-- updated_at stamping
CREATE OR REPLACE FUNCTION set_updated_at() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    NEW.updated_at := now();
    RETURN NEW;
END $$;

DO $$
DECLARE t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['app_setting', 'app_user', 'customer', 'site', 'vehicle', 'vehicle_owner', 'rental_contract',
                             'vehicle_document', 'driver', 'driver_attendance', 'trip', 'maintenance_service', 'officer']
    LOOP
        EXECUTE format('DROP TRIGGER IF EXISTS trg_%1$s_updated_at ON %1$I', t);
        EXECUTE format('CREATE TRIGGER trg_%1$s_updated_at BEFORE UPDATE ON %1$I FOR EACH ROW EXECUTE FUNCTION set_updated_at()', t);
    END LOOP;
END $$;

-- Rate/wage versions are immutable history: only an open period may be closed, once.
CREATE OR REPLACE FUNCTION guard_effective_period_history() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'UPDATE' THEN
        IF OLD.effective_to IS NOT NULL OR NEW.effective_to IS NULL
           OR (to_jsonb(NEW) - 'effective_to') IS DISTINCT FROM (to_jsonb(OLD) - 'effective_to') THEN
            RAISE EXCEPTION USING ERRCODE = '23514',
                MESSAGE = format('%s rows are immutable history; only closing an open period (setting effective_to) is allowed.', TG_TABLE_NAME);
        END IF;
    END IF;
    RETURN COALESCE(NEW, OLD);
END $$;

DROP TRIGGER IF EXISTS trg_site_rate_history ON site_rate;
CREATE TRIGGER trg_site_rate_history BEFORE UPDATE ON site_rate
    FOR EACH ROW EXECUTE FUNCTION guard_effective_period_history();
DROP TRIGGER IF EXISTS trg_driver_wage_history ON driver_wage_rate;
CREATE TRIGGER trg_driver_wage_history BEFORE UPDATE ON driver_wage_rate
    FOR EACH ROW EXECUTE FUNCTION guard_effective_period_history();

-- Every trip date must be covered by exactly one site rate (deferred to commit so "close old rate,
-- insert new rate, insert trip" can run in one transaction in any order).
CREATE OR REPLACE FUNCTION assert_site_rate_coverage(p_site_id uuid) RETURNS void LANGUAGE plpgsql AS $$
DECLARE uncovered date;
BEGIN
    SELECT t.trip_date INTO uncovered
    FROM trip t
    WHERE t.site_id = p_site_id
      AND NOT EXISTS (SELECT 1 FROM site_rate r
                      WHERE r.site_id = t.site_id
                        AND t.trip_date >= r.effective_from
                        AND (r.effective_to IS NULL OR t.trip_date <= r.effective_to))
    LIMIT 1;
    IF uncovered IS NOT NULL THEN
        RAISE EXCEPTION USING ERRCODE = '23514',
            MESSAGE = format('Site %s has a trip on %s with no rate in effect.', p_site_id, uncovered);
    END IF;
END $$;

CREATE OR REPLACE FUNCTION trg_check_trip_rate() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM assert_site_rate_coverage(NEW.site_id);
    RETURN NULL;
END $$;

CREATE OR REPLACE FUNCTION trg_check_site_rate_change() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM assert_site_rate_coverage(OLD.site_id);
    RETURN NULL;
END $$;

DROP TRIGGER IF EXISTS trg_trip_rate_coverage ON trip;
CREATE CONSTRAINT TRIGGER trg_trip_rate_coverage AFTER INSERT OR UPDATE OF trip_date, site_id ON trip
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trg_check_trip_rate();
DROP TRIGGER IF EXISTS trg_site_rate_coverage ON site_rate;
CREATE CONSTRAINT TRIGGER trg_site_rate_coverage AFTER UPDATE OR DELETE ON site_rate
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trg_check_site_rate_change();

-- A day marked present must have a wage in effect for that driver.
CREATE OR REPLACE FUNCTION assert_driver_wage_coverage(p_driver_id uuid) RETURNS void LANGUAGE plpgsql AS $$
DECLARE uncovered date;
BEGIN
    SELECT a.work_date INTO uncovered
    FROM driver_attendance a
    JOIN attendance_status s ON s.code = a.attendance_status_code
    WHERE a.driver_id = p_driver_id
      AND s.pay_fraction > 0
      AND NOT EXISTS (SELECT 1 FROM driver_wage_rate w
                      WHERE w.driver_id = a.driver_id
                        AND a.work_date >= w.effective_from
                        AND (w.effective_to IS NULL OR a.work_date <= w.effective_to))
    LIMIT 1;
    IF uncovered IS NOT NULL THEN
        RAISE EXCEPTION USING ERRCODE = '23514',
            MESSAGE = format('Driver %s is present on %s with no daily wage in effect.', p_driver_id, uncovered);
    END IF;
END $$;

CREATE OR REPLACE FUNCTION trg_check_attendance_wage() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM assert_driver_wage_coverage(NEW.driver_id);
    RETURN NULL;
END $$;

CREATE OR REPLACE FUNCTION trg_check_wage_change() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM assert_driver_wage_coverage(OLD.driver_id);
    RETURN NULL;
END $$;

DROP TRIGGER IF EXISTS trg_attendance_wage_coverage ON driver_attendance;
CREATE CONSTRAINT TRIGGER trg_attendance_wage_coverage AFTER INSERT OR UPDATE OF work_date, driver_id, attendance_status_code ON driver_attendance
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trg_check_attendance_wage();
DROP TRIGGER IF EXISTS trg_driver_wage_coverage ON driver_wage_rate;
CREATE CONSTRAINT TRIGGER trg_driver_wage_coverage AFTER UPDATE OR DELETE ON driver_wage_rate
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trg_check_wage_change();

-- A receipt's site must belong to the receipt's customer.
CREATE OR REPLACE FUNCTION trg_check_receipt_site_customer() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM customer_receipt cr JOIN site s ON s.customer_id = cr.customer_id
                   WHERE cr.txn_id = NEW.txn_id AND s.site_id = NEW.site_id) THEN
        RAISE EXCEPTION USING ERRCODE = '23503',
            MESSAGE = format('Site %s does not belong to the customer of receipt %s.', NEW.site_id, NEW.txn_id);
    END IF;
    RETURN NEW;
END $$;

DROP TRIGGER IF EXISTS trg_customer_receipt_site_customer ON customer_receipt_site;
CREATE TRIGGER trg_customer_receipt_site_customer BEFORE INSERT OR UPDATE ON customer_receipt_site
    FOR EACH ROW EXECUTE FUNCTION trg_check_receipt_site_customer();

-- Total participation: every money_transaction must have its matching subtype row by commit.
CREATE OR REPLACE FUNCTION trg_check_transaction_subtype() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE has_subtype boolean;
BEGIN
    has_subtype := CASE NEW.transaction_type_code
        WHEN 'CUSTOMER_ADVANCE' THEN EXISTS (SELECT 1 FROM customer_receipt WHERE txn_id = NEW.txn_id)
        WHEN 'CUSTOMER_PAYMENT' THEN EXISTS (SELECT 1 FROM customer_receipt WHERE txn_id = NEW.txn_id)
        WHEN 'DRIVER_ADVANCE'   THEN EXISTS (SELECT 1 FROM driver_advance   WHERE txn_id = NEW.txn_id)
        WHEN 'RENTAL_PAYMENT'   THEN EXISTS (SELECT 1 FROM rental_payment   WHERE txn_id = NEW.txn_id)
        WHEN 'FUEL_PURCHASE'    THEN EXISTS (SELECT 1 FROM fuel_purchase    WHERE txn_id = NEW.txn_id)
        WHEN 'VEHICLE_EXPENSE'  THEN EXISTS (SELECT 1 FROM vehicle_expense  WHERE txn_id = NEW.txn_id)
        WHEN 'OFFICER_PAYMENT'  THEN EXISTS (SELECT 1 FROM officer_payment  WHERE txn_id = NEW.txn_id)
        WHEN 'GENERAL_EXPENSE'  THEN EXISTS (SELECT 1 FROM general_expense  WHERE txn_id = NEW.txn_id)
        ELSE false
    END;
    IF NOT has_subtype THEN
        RAISE EXCEPTION USING ERRCODE = '23514',
            MESSAGE = format('Transaction %s (%s) has no matching detail row.', NEW.txn_id, NEW.transaction_type_code);
    END IF;
    RETURN NULL;
END $$;

DROP TRIGGER IF EXISTS trg_money_transaction_subtype ON money_transaction;
CREATE CONSTRAINT TRIGGER trg_money_transaction_subtype AFTER INSERT ON money_transaction
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION trg_check_transaction_subtype();

-- Financial and audit history is never edited in place: only cancellation fields may change.
CREATE OR REPLACE FUNCTION trg_guard_money_transaction() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION USING ERRCODE = '23514', MESSAGE = 'Money transactions cannot be deleted; cancel them instead.';
    END IF;
    IF OLD.cancelled_at IS NOT NULL THEN
        RAISE EXCEPTION USING ERRCODE = '23514', MESSAGE = format('Transaction %s is already cancelled.', OLD.txn_id);
    END IF;
    IF (to_jsonb(NEW) - ARRAY['cancelled_at', 'cancelled_by', 'cancellation_reason'])
       IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['cancelled_at', 'cancelled_by', 'cancellation_reason']) THEN
        RAISE EXCEPTION USING ERRCODE = '23514', MESSAGE = 'Only cancellation fields of a money transaction may change.';
    END IF;
    RETURN NEW;
END $$;

DROP TRIGGER IF EXISTS trg_money_transaction_guard ON money_transaction;
CREATE TRIGGER trg_money_transaction_guard BEFORE UPDATE OR DELETE ON money_transaction
    FOR EACH ROW EXECUTE FUNCTION trg_guard_money_transaction();

CREATE OR REPLACE FUNCTION trg_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION USING ERRCODE = '23514', MESSAGE = format('%s is append-only.', TG_TABLE_NAME);
END $$;

DROP TRIGGER IF EXISTS trg_audit_log_append_only ON audit_log;
CREATE TRIGGER trg_audit_log_append_only BEFORE UPDATE OR DELETE ON audit_log
    FOR EACH ROW EXECUTE FUNCTION trg_append_only();

-- =====================================================================================
-- 13. Derived data (views) — replaces every stored total / copied value in the old model
-- =====================================================================================

CREATE VIEW v_trip_billing AS
SELECT t.trip_id,
       t.trip_date,
       t.shift_code,
       t.vehicle_id,
       t.driver_id,
       t.site_id,
       s.customer_id,
       t.chakkar_count,
       r.rate_per_chakkar                     AS applicable_rate,
       t.chakkar_count * r.rate_per_chakkar   AS total_amount,
       t.cancelled_at IS NOT NULL             AS is_cancelled
FROM trip t
JOIN site s ON s.site_id = t.site_id
JOIN site_rate r ON r.site_id = t.site_id
                AND t.trip_date >= r.effective_from
                AND (r.effective_to IS NULL OR t.trip_date <= r.effective_to);

CREATE VIEW v_driver_current_wage AS
SELECT w.driver_id, w.daily_wage, w.effective_from
FROM driver_wage_rate w
WHERE w.effective_from <= current_date
  AND (w.effective_to IS NULL OR w.effective_to >= current_date);

CREATE VIEW v_attendance_wage AS
SELECT a.driver_attendance_id,
       a.driver_id,
       a.work_date,
       a.attendance_status_code,
       s.pay_fraction > 0                                                          AS is_present,
       a.vehicle_id,
       a.shift_code,
       round(COALESCE(w.daily_wage, 0) * s.pay_fraction, 2)                        AS daily_wage,
       COALESCE(d.total_deductions, 0)                                             AS total_deductions,
       round(COALESCE(w.daily_wage, 0) * s.pay_fraction, 2) - COALESCE(d.total_deductions, 0) AS net_payable,
       COALESCE(tc.chakkars, 0)                                                    AS chakkar_count
FROM driver_attendance a
JOIN attendance_status s ON s.code = a.attendance_status_code
LEFT JOIN driver_wage_rate w ON w.driver_id = a.driver_id
                            AND a.work_date >= w.effective_from
                            AND (w.effective_to IS NULL OR a.work_date <= w.effective_to)
LEFT JOIN (SELECT driver_attendance_id, SUM(amount) AS total_deductions
           FROM attendance_deduction GROUP BY driver_attendance_id) d
       ON d.driver_attendance_id = a.driver_attendance_id
LEFT JOIN (SELECT driver_id, trip_date, SUM(chakkar_count) AS chakkars
           FROM trip WHERE cancelled_at IS NULL GROUP BY driver_id, trip_date) tc
       ON tc.driver_id = a.driver_id AND tc.trip_date = a.work_date;

-- Unified cash/bank ledger: direction from transaction_type, pool from payment_mode, description from the subtype.
CREATE VIEW v_ledger AS
SELECT m.txn_id,
       m.txn_date,
       m.transaction_type_code,
       tt.direction,
       m.amount,
       CASE tt.direction WHEN 'IN' THEN m.amount ELSE -m.amount END AS signed_amount,
       m.payment_mode_code,
       pm.settlement_account,
       m.reference_number,
       COALESCE(
           c.contact_name,
           dr.full_name,
           vo.full_name,
           fv.registration_number,
           ev.registration_number,
           ofc.full_name || ': ' || op.purpose,
           gc.name)                                                AS counterparty,
       m.cancelled_at IS NOT NULL                                  AS is_cancelled
FROM money_transaction m
JOIN transaction_type tt ON tt.code = m.transaction_type_code
JOIN payment_mode pm     ON pm.code = m.payment_mode_code
LEFT JOIN customer_receipt cr ON cr.txn_id = m.txn_id
LEFT JOIN customer c          ON c.customer_id = cr.customer_id
LEFT JOIN driver_advance da   ON da.txn_id = m.txn_id
LEFT JOIN driver dr           ON dr.driver_id = da.driver_id
LEFT JOIN rental_payment rp   ON rp.txn_id = m.txn_id
LEFT JOIN rental_contract rc  ON rc.rental_contract_id = rp.rental_contract_id
LEFT JOIN vehicle_owner vo    ON vo.owner_id = rc.owner_id
LEFT JOIN fuel_purchase fp    ON fp.txn_id = m.txn_id
LEFT JOIN vehicle fv          ON fv.vehicle_id = fp.vehicle_id
LEFT JOIN vehicle_expense ve  ON ve.txn_id = m.txn_id
LEFT JOIN vehicle ev          ON ev.vehicle_id = ve.vehicle_id
LEFT JOIN officer_payment op  ON op.txn_id = m.txn_id
LEFT JOIN officer ofc         ON ofc.officer_id = op.officer_id
LEFT JOIN general_expense ge  ON ge.txn_id = m.txn_id
LEFT JOIN expense_category gc ON gc.expense_category_id = ge.expense_category_id;

CREATE VIEW v_liquidity AS
SELECT settlement_account, SUM(signed_amount) AS balance
FROM v_ledger
WHERE NOT is_cancelled
GROUP BY settlement_account;

CREATE VIEW v_customer_balance AS
SELECT c.customer_id,
       COALESCE(b.billing, 0)  AS total_billing,
       COALESCE(r.advances, 0) AS total_advance,
       COALESCE(r.payments, 0) AS total_payment,
       c.opening_balance + COALESCE(b.billing, 0) - COALESCE(r.advances, 0) - COALESCE(r.payments, 0) AS outstanding
FROM customer c
LEFT JOIN (SELECT customer_id, SUM(total_amount) AS billing
           FROM v_trip_billing WHERE NOT is_cancelled GROUP BY customer_id) b
       ON b.customer_id = c.customer_id
LEFT JOIN (SELECT cr.customer_id,
                  SUM(m.amount) FILTER (WHERE cr.transaction_type_code = 'CUSTOMER_ADVANCE') AS advances,
                  SUM(m.amount) FILTER (WHERE cr.transaction_type_code = 'CUSTOMER_PAYMENT') AS payments
           FROM customer_receipt cr
           JOIN money_transaction m ON m.txn_id = cr.txn_id AND m.cancelled_at IS NULL
           GROUP BY cr.customer_id) r
       ON r.customer_id = c.customer_id;

CREATE VIEW v_site_progress AS
SELECT s.site_id,
       s.customer_id,
       s.target_chakkar,
       COALESCE(t.completed, 0)                                   AS completed_chakkar,
       GREATEST(s.target_chakkar - COALESCE(t.completed, 0), 0)   AS remaining_chakkar,
       CASE WHEN s.target_chakkar > 0
            THEN round(COALESCE(t.completed, 0)::numeric / s.target_chakkar * 100, 1) ELSE 0 END AS progress_percent,
       COALESCE(t.revenue, 0)                                     AS total_revenue,
       cr.rate_per_chakkar                                        AS current_rate
FROM site s
LEFT JOIN (SELECT site_id, SUM(chakkar_count) AS completed, SUM(total_amount) AS revenue
           FROM v_trip_billing WHERE NOT is_cancelled GROUP BY site_id) t
       ON t.site_id = s.site_id
LEFT JOIN site_rate cr ON cr.site_id = s.site_id
                      AND cr.effective_from <= current_date
                      AND (cr.effective_to IS NULL OR cr.effective_to >= current_date);

CREATE VIEW v_vehicle_odometer AS
SELECT v.vehicle_id,
       GREATEST(v.opening_odometer,
                COALESCE((SELECT MAX(fp.odometer_reading) FROM fuel_purchase fp
                          JOIN money_transaction m ON m.txn_id = fp.txn_id AND m.cancelled_at IS NULL
                          WHERE fp.vehicle_id = v.vehicle_id), 0),
                COALESCE((SELECT MAX(ms.service_odometer) FROM maintenance_service ms
                          WHERE ms.vehicle_id = v.vehicle_id), 0)) AS current_odometer
FROM vehicle v;

CREATE VIEW v_fuel_purchase AS
SELECT fp.txn_id, m.txn_date, fp.vehicle_id, fp.driver_id, fp.fuel_type_code, fp.litres,
       round(m.amount / fp.litres, 2) AS rate_per_litre, m.amount AS total_cost,
       fp.odometer_reading, fp.vendor, m.payment_mode_code, m.reference_number,
       m.cancelled_at IS NOT NULL AS is_cancelled
FROM fuel_purchase fp
JOIN money_transaction m ON m.txn_id = fp.txn_id;

CREATE VIEW v_rental_contract_balance AS
SELECT rc.rental_contract_id,
       rc.vehicle_id,
       rc.owner_id,
       CASE rc.rent_basis_code
           WHEN 'PER_CHAKKAR' THEN rc.rent_rate * COALESCE(tc.chakkars, 0)
           WHEN 'MONTHLY'     THEN round(rc.rent_rate * (COALESCE(rc.released_on, current_date) - rc.hired_on + 1) / 30.0, 2)
           ELSE rc.rent_rate * (COALESCE(rc.released_on, current_date) - rc.hired_on + 1)
       END                    AS accrued_rent,
       COALESCE(p.paid, 0)    AS amount_paid
FROM rental_contract rc
LEFT JOIN (SELECT t.vehicle_id, rc2.rental_contract_id, SUM(t.chakkar_count) AS chakkars
           FROM trip t
           JOIN rental_contract rc2 ON rc2.vehicle_id = t.vehicle_id
                                   AND t.trip_date >= rc2.hired_on
                                   AND (rc2.released_on IS NULL OR t.trip_date <= rc2.released_on)
           WHERE t.cancelled_at IS NULL
           GROUP BY t.vehicle_id, rc2.rental_contract_id) tc
       ON tc.rental_contract_id = rc.rental_contract_id
LEFT JOIN (SELECT rp.rental_contract_id, SUM(m.amount) AS paid
           FROM rental_payment rp
           JOIN money_transaction m ON m.txn_id = rp.txn_id AND m.cancelled_at IS NULL
           GROUP BY rp.rental_contract_id) p
       ON p.rental_contract_id = rc.rental_contract_id;

-- =====================================================================================
-- 14. Access: the API connects with its own database credentials; Supabase's public Data API
--     roles (anon, authenticated) get no access to this schema.
-- =====================================================================================
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
        REVOKE ALL ON SCHEMA ashpro FROM anon;
        REVOKE ALL ON ALL TABLES IN SCHEMA ashpro FROM anon;
    END IF;
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
        REVOKE ALL ON SCHEMA ashpro FROM authenticated;
        REVOKE ALL ON ALL TABLES IN SCHEMA ashpro FROM authenticated;
    END IF;
END $$;

COMMIT;
