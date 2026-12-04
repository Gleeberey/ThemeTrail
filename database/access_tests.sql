-- ThemeTrail: database access tests.

BEGIN;

SET LOCAL ROLE themetrail_app;

DO $$
BEGIN
    RAISE NOTICE 'Current role: %', current_user;

    -- Test 1: Reading data is allowed.

    PERFORM COUNT(*) FROM cities;
    PERFORM COUNT(*) FROM themes;
    PERFORM COUNT(*) FROM routes;
    PERFORM COUNT(*) FROM places;
    PERFORM COUNT(*) FROM route_places;

    RAISE NOTICE 'PASS: Test 1 - Read access allowed';


    -- Test 2: Inserting data is denied.

    BEGIN
        INSERT INTO route_places (
            route_id, place_id, visit_order
        )
        SELECT route_id, place_id, visit_order
        FROM route_places
        WHERE FALSE;

        RAISE EXCEPTION 'FAIL: Test 2';
    EXCEPTION
        WHEN insufficient_privilege THEN
            RAISE NOTICE 'PASS: Test 2 - Insert denied';
    END;


    -- Test 3: Updating data is denied.

    BEGIN
        UPDATE routes
        SET title = 'Test'
        WHERE FALSE;

        RAISE EXCEPTION 'FAIL: Test 3';
    EXCEPTION
        WHEN insufficient_privilege THEN
            RAISE NOTICE 'PASS: Test 3 - Update denied';
    END;


    -- Test 4: Deleting data is denied.

    BEGIN
        DELETE FROM routes
        WHERE FALSE;

        RAISE EXCEPTION 'FAIL: Test 4';
    EXCEPTION
        WHEN insufficient_privilege THEN
            RAISE NOTICE 'PASS: Test 4 - Delete denied';
    END;


    -- Test 5: Schema creation privileges are denied.

    IF has_schema_privilege(
        current_user, 'public', 'CREATE'
    ) THEN
        RAISE EXCEPTION 'FAIL: Test 5';
    END IF;

    RAISE NOTICE 'PASS: Test 5 - Schema CREATE privilege denied';

    RAISE NOTICE 'All 5 access tests passed successfully';

END;
$$;

ROLLBACK;