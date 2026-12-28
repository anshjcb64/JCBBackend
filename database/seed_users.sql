-- =====================================================================================
-- Creates the first Logistic System accounts. Run after schema.sql.
--
-- 1. Replace every value in angle brackets in the VALUES list (emails, names, passwords).
--    Phones are optional: NULL or 10–15 digits with an optional leading +.
--    Passwords need at least 8 characters. Never commit this file with real passwords.
-- 2. Supabase dashboard → SQL Editor → paste the whole file → Run
--    (or: psql "<connection>" -f seed_users.sql)
--
-- Everything runs as one DO statement, so it needs no session state (no temp tables) and is
-- atomic: if any row is invalid, no account is created or changed.
-- Passwords are hashed with bcrypt (cost 12) inside PostgreSQL; plaintext is never stored.
-- Re-running with the same email updates that account instead of failing.
-- =====================================================================================

DO $$
DECLARE
    u record;
BEGIN
    FOR u IN
        SELECT btrim(v.email) AS email, btrim(v.full_name) AS full_name, v.phone, v.role_code, v.plain_password
        FROM (VALUES
            --  email                          full name              phone  role           password
            ('anshr9311@gmail.com', 'Ansh Rajpoot', NULL, 'SUPER_ADMIN', 'Anshsweety@23'),
            ('anshjcb64@gmail.com',  'JCB Admin',   NULL, 'ADMIN',       'Ansh@JCB@23')
        ) AS v(email, full_name, phone, role_code, plain_password)
    LOOP
        IF u.email LIKE '<%' OR u.full_name LIKE '<%' OR u.plain_password LIKE '<%' THEN
            RAISE EXCEPTION 'Replace every <placeholder> in seed_users.sql before running it.';
        END IF;
        IF length(u.plain_password) < 8 THEN
            RAISE EXCEPTION 'Password for % must be at least 8 characters.', u.email;
        END IF;
        IF NOT EXISTS (SELECT 1 FROM ashpro.role r WHERE r.code = u.role_code) THEN
            RAISE EXCEPTION 'Unknown role % for %. Valid roles: %.', u.role_code, u.email,
                (SELECT string_agg(r.code, ', ' ORDER BY r.sort_order) FROM ashpro.role r);
        END IF;

        INSERT INTO ashpro.app_user (email, full_name, phone, role_code, password_hash, is_active)
        VALUES (lower(u.email), u.full_name, u.phone, u.role_code,
                extensions.crypt(u.plain_password, extensions.gen_salt('bf', 12)), true)
        ON CONFLICT (email) DO UPDATE
            SET full_name     = EXCLUDED.full_name,
                phone         = EXCLUDED.phone,
                role_code     = EXCLUDED.role_code,
                password_hash = EXCLUDED.password_hash,
                is_active     = true;

        RAISE NOTICE 'Saved % (%).', lower(u.email), u.role_code;
    END LOOP;
END $$;

-- Shows the accounts that now exist.
SELECT email, full_name, role_code, is_active, created_at
FROM ashpro.app_user
ORDER BY created_at;
