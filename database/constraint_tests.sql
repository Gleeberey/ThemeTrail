BEGIN;

DO $$
DECLARE
    v_route_id INTEGER;
    v_place_id INTEGER;
    v_next_order INTEGER;
    v_missing_id INTEGER := -1;
BEGIN
    -- Prepare test data.

    SELECT route_id, place_id
    INTO STRICT v_route_id, v_place_id
    FROM route_places
    ORDER BY route_id, visit_order
    LIMIT 1;

    SELECT MAX(visit_order) + 1
    INTO v_next_order
    FROM route_places
    WHERE route_id = v_route_id;

    IF EXISTS (SELECT 1 FROM routes WHERE id = v_missing_id)
       OR EXISTS (SELECT 1 FROM places WHERE id = v_missing_id)
    THEN
        RAISE EXCEPTION 'Invalid test setup: ID already exists';
    END IF;


    -- Test 1: Reject a non-existing route.

    BEGIN
        INSERT INTO route_places (
            route_id, place_id, visit_order
        )
        VALUES (v_missing_id, v_place_id, 1);

        RAISE EXCEPTION 'FAIL: Test 1';
    EXCEPTION
        WHEN foreign_key_violation THEN
            RAISE NOTICE 'PASS: Test 1 - Invalid route rejected';
    END;


    -- Test 2: Reject a non-existing place.

    BEGIN
        INSERT INTO route_places (
            route_id, place_id, visit_order
        )
        VALUES (v_route_id, v_missing_id, v_next_order);

        RAISE EXCEPTION 'FAIL: Test 2';
    EXCEPTION
        WHEN foreign_key_violation THEN
            RAISE NOTICE 'PASS: Test 2 - Invalid place rejected';
    END;


    -- Test 3: Reject invalid latitude.

    BEGIN
        UPDATE places
        SET latitude = 91, longitude = 25
        WHERE id = v_place_id;

        RAISE EXCEPTION 'FAIL: Test 3';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 3 - Invalid latitude rejected';
    END;


    -- Test 4: Reject invalid longitude.

    BEGIN
        UPDATE places
        SET latitude = 54, longitude = 181
        WHERE id = v_place_id;

        RAISE EXCEPTION 'FAIL: Test 4';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 4 - Invalid longitude rejected';
    END;


    -- Test 5: Reject latitude without longitude.

    BEGIN
        UPDATE places
        SET latitude = 54, longitude = NULL
        WHERE id = v_place_id;

        RAISE EXCEPTION 'FAIL: Test 5';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 5 - Missing longitude rejected';
    END;


    -- Test 6: Reject longitude without latitude.

    BEGIN
        UPDATE places
        SET latitude = NULL, longitude = 25
        WHERE id = v_place_id;

        RAISE EXCEPTION 'FAIL: Test 6';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 6 - Missing latitude rejected';
    END;


    -- Test 7: Accept valid coordinates.

    UPDATE places
    SET latitude = 54.687157,
        longitude = 25.279652
    WHERE id = v_place_id;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'FAIL: Test 7';
    END IF;

    RAISE NOTICE 'PASS: Test 7 - Valid coordinates accepted';

    RAISE NOTICE 'All 7 constraint tests passed successfully';

END;
$$;

ROLLBACK;