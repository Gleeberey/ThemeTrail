
-- ThemeTrail: stored procedure tests.
-- Execute as a database administrator.

BEGIN;

DO $$
DECLARE
    v_route_id INTEGER;
    v_original_places INTEGER[];
    v_expected_places INTEGER[];
    v_actual_places INTEGER[];
    v_actual_order INTEGER[];
    v_other_city_id INTEGER;
    v_other_place_id INTEGER;
    v_missing_id INTEGER := -1;
BEGIN

    -- Prepare test data.

    SELECT route_id
    INTO STRICT v_route_id
    FROM public.route_places
    GROUP BY route_id
    HAVING COUNT(*) >= 3
    ORDER BY route_id
    LIMIT 1;

    SELECT array_agg(place_id ORDER BY visit_order)
    INTO v_original_places
    FROM public.route_places
    WHERE route_id = v_route_id;

    v_expected_places := ARRAY[
        v_original_places[2],
        v_original_places[1]
    ];

    IF EXISTS (
        SELECT 1 FROM public.routes WHERE id = v_missing_id
    ) OR EXISTS (
        SELECT 1 FROM public.places WHERE id = v_missing_id
    ) THEN
        RAISE EXCEPTION 'Invalid test setup';
    END IF;

    INSERT INTO public.cities (name, country_code)
    VALUES ('ThemeTrail Procedure Test City', 'LT')
    RETURNING id INTO v_other_city_id;

    INSERT INTO public.places (
        city_id, name, description, address
    )
    VALUES (
        v_other_city_id,
        'Test Place',
        'Temporary procedure test data',
        'Test Address'
    )
    RETURNING id INTO v_other_place_id;


    -- Test 1: Replace route places and their visiting order.

    CALL public.replace_route_places(
        v_route_id, v_expected_places
    );

    SELECT
        array_agg(place_id ORDER BY visit_order),
        array_agg(visit_order ORDER BY visit_order)
    INTO v_actual_places, v_actual_order
    FROM public.route_places
    WHERE route_id = v_route_id;

    IF v_actual_places IS DISTINCT FROM v_expected_places
       OR v_actual_order IS DISTINCT FROM ARRAY[1, 2]
    THEN
        RAISE EXCEPTION 'FAIL: Test 1';
    END IF;

    RAISE NOTICE 'PASS: Test 1 - Route places replaced correctly';


    -- Test 2: Reject an empty array.

    BEGIN
        CALL public.replace_route_places(
            v_route_id, ARRAY[]::INTEGER[]
        );

        RAISE EXCEPTION 'FAIL: Test 2';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 2 - Empty array rejected';
    END;


    -- Test 3: Reject a NULL array.

    BEGIN
        CALL public.replace_route_places(
            v_route_id, NULL::INTEGER[]
        );

        RAISE EXCEPTION 'FAIL: Test 3';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 3 - NULL array rejected';
    END;


    -- Test 4: Reject NULL place identifiers.

    BEGIN
        CALL public.replace_route_places(
            v_route_id, ARRAY[v_original_places[1], NULL]
        );

        RAISE EXCEPTION 'FAIL: Test 4';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 4 - NULL place ID rejected';
    END;


    -- Test 5: Reject duplicate places.

    BEGIN
        CALL public.replace_route_places(
            v_route_id,
            ARRAY[v_original_places[1], v_original_places[1]]
        );

        RAISE EXCEPTION 'FAIL: Test 5';
    EXCEPTION
        WHEN unique_violation THEN
            RAISE NOTICE 'PASS: Test 5 - Duplicate places rejected';
    END;


    -- Test 6: Reject a non-existing route.

    BEGIN
        CALL public.replace_route_places(
            v_missing_id, v_expected_places
        );

        RAISE EXCEPTION 'FAIL: Test 6';
    EXCEPTION
        WHEN foreign_key_violation THEN
            RAISE NOTICE 'PASS: Test 6 - Invalid route rejected';
    END;


    -- Test 7: Reject a non-existing place.

    BEGIN
        CALL public.replace_route_places(
            v_route_id,
            ARRAY[v_original_places[1], v_missing_id]
        );

        RAISE EXCEPTION 'FAIL: Test 7';
    EXCEPTION
        WHEN foreign_key_violation THEN
            RAISE NOTICE 'PASS: Test 7 - Invalid place rejected';
    END;


    -- Test 8: Reject a place from another city.

    BEGIN
        CALL public.replace_route_places(
            v_route_id,
            ARRAY[v_original_places[1], v_other_place_id]
        );

        RAISE EXCEPTION 'FAIL: Test 8';
    EXCEPTION
        WHEN check_violation THEN
            IF SQLERRM <> 'Route and place must belong to the same city'
            THEN
                RAISE;
            END IF;

            RAISE NOTICE 'PASS: Test 8 - Cross-city place rejected';
    END;


    -- Test 9: Verify atomicity after failed operations.

    SELECT
        array_agg(place_id ORDER BY visit_order),
        array_agg(visit_order ORDER BY visit_order)
    INTO v_actual_places, v_actual_order
    FROM public.route_places
    WHERE route_id = v_route_id;

    IF v_actual_places IS DISTINCT FROM v_expected_places
       OR v_actual_order IS DISTINCT FROM ARRAY[1, 2]
    THEN
        RAISE EXCEPTION 'FAIL: Test 9';
    END IF;

    RAISE NOTICE 'PASS: Test 9 - Route preserved after failed operations';

END;
$$;


-- Test 10: Verify application role restrictions.

SET LOCAL ROLE themetrail_app;

DO $$
DECLARE
    v_route_id INTEGER;
    v_place_ids INTEGER[];
BEGIN
    SELECT route_id
    INTO STRICT v_route_id
    FROM public.routes r
    JOIN public.route_places rp ON rp.route_id = r.id
    GROUP BY route_id
    ORDER BY route_id
    LIMIT 1;

    SELECT array_agg(place_id ORDER BY visit_order)
    INTO v_place_ids
    FROM public.route_places
    WHERE route_id = v_route_id;

    BEGIN
        CALL public.replace_route_places(
            v_route_id, v_place_ids
        );

        RAISE EXCEPTION 'FAIL: Test 10';
    EXCEPTION
        WHEN insufficient_privilege THEN
            RAISE NOTICE 'PASS: Test 10 - Application execution denied';
    END;

    RAISE NOTICE 'All 10 procedure tests passed successfully';

END;
$$;

ROLLBACK;
