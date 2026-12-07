-- ThemeTrail: tests for migration 004 (processed_message).
-- Execute as a database administrator after 004_processed_message.sql.

BEGIN;

DO $$
DECLARE
    v_id UUID := '00000000-0000-4000-8000-000000000004';
BEGIN
    -- Test 1: Columns and primary key.

    IF (SELECT COUNT(*) FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'processed_message'
          AND ((column_name = 'message_id' AND data_type = 'uuid')
            OR (column_name = 'processed_at' AND data_type = 'timestamp with time zone'))) <> 2
    THEN
        RAISE EXCEPTION 'FAIL: Test 1 - processed_message columns';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint
                   WHERE conrelid = 'public.processed_message'::regclass AND contype = 'p')
    THEN
        RAISE EXCEPTION 'FAIL: Test 1 - primary key';
    END IF;

    RAISE NOTICE 'PASS: Test 1 - processed_message columns and primary key';

    -- Test 2: A message id can be recorded only once.

    INSERT INTO processed_message (message_id) VALUES (v_id);
    BEGIN
        INSERT INTO processed_message (message_id) VALUES (v_id);
        RAISE EXCEPTION 'FAIL: Test 2 - duplicate message id accepted';
    EXCEPTION WHEN unique_violation THEN
        RAISE NOTICE 'PASS: Test 2 - Duplicate message id is rejected';
    END;

    -- Test 3: Privileges of the importer role.

    IF NOT (has_table_privilege('themetrail_importer', 'public.processed_message', 'SELECT')
        AND has_table_privilege('themetrail_importer', 'public.processed_message', 'INSERT'))
    THEN
        RAISE EXCEPTION 'FAIL: Test 3 - missing privilege';
    END IF;

    IF has_table_privilege('themetrail_importer', 'public.processed_message', 'UPDATE')
       OR has_table_privilege('themetrail_importer', 'public.processed_message', 'DELETE')
       OR has_table_privilege('themetrail_importer', 'public.processed_message', 'TRUNCATE')
       OR has_table_privilege('themetrail_app', 'public.processed_message', 'SELECT')
    THEN
        RAISE EXCEPTION 'FAIL: Test 3 - excessive privilege';
    END IF;

    RAISE NOTICE 'PASS: Test 3 - Importer can read and insert only; API role has no access';

    RAISE NOTICE 'All 3 processed_message tests passed successfully';
END;
$$;

ROLLBACK;
