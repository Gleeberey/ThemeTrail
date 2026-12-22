-- ThemeTrail: tests for migration 007 (place data checked date).
-- Execute as a database administrator after 007_place_data_checked.sql. Every change is rolled back.

BEGIN;

DO $$
DECLARE
    v_city_id INTEGER;
    v_place_id INTEGER;
BEGIN
    -- Test 1: the column exists, is nullable and keeps the time zone.
    IF NOT EXISTS (SELECT 1 FROM information_schema.columns
                   WHERE table_schema = 'public' AND table_name = 'places' AND column_name = 'data_checked_at'
                     AND data_type = 'timestamp with time zone' AND is_nullable = 'YES') THEN
        RAISE EXCEPTION 'FAIL: Test 1 - data_checked_at column';
    END IF;
    RAISE NOTICE 'PASS: Test 1 - data_checked_at column exists';

    INSERT INTO cities (name, country_code) VALUES ('Checked Test City', 'XX') RETURNING id INTO v_city_id;

    -- Test 2: a place without a date is accepted (unknown stays empty).
    INSERT INTO places (city_id, name, description, address)
    VALUES (v_city_id, 'Checked Test Place', 'Описание.', 'Address 1')
    RETURNING id INTO v_place_id;
    IF (SELECT data_checked_at FROM places WHERE id = v_place_id) IS NOT NULL THEN
        RAISE EXCEPTION 'FAIL: Test 2 - default is not NULL';
    END IF;
    RAISE NOTICE 'PASS: Test 2 - Unknown date stays NULL';

    -- Test 3: a real fetch time is accepted.
    UPDATE places SET data_checked_at = TIMESTAMPTZ '2026-12-09 15:41:58+00' WHERE id = v_place_id;
    RAISE NOTICE 'PASS: Test 3 - Fetch time accepted';

    -- Test 4: an impossible date is rejected.
    BEGIN
        UPDATE places SET data_checked_at = TIMESTAMPTZ '1970-01-01 00:00:00+00' WHERE id = v_place_id;
        RAISE EXCEPTION 'FAIL: Test 4 - impossible date accepted';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'PASS: Test 4 - Impossible date rejected';
    END;
END;
$$;

ROLLBACK;
