BEGIN;

DO $$
DECLARE
    v_route_id INTEGER;
    v_place_id INTEGER;
    v_city_id INTEGER;
    v_other_city_id INTEGER;
    v_other_place_id INTEGER;
    v_valid_place_id INTEGER;
    v_visit_order INTEGER;
    v_next_order INTEGER;
BEGIN
    -- Prepare test data.

    SELECT rp.route_id, rp.place_id, r.city_id, rp.visit_order
    INTO STRICT v_route_id, v_place_id, v_city_id, v_visit_order
    FROM route_places rp
    JOIN routes r ON r.id = rp.route_id
    ORDER BY rp.route_id, rp.visit_order
    LIMIT 1;

    SELECT MAX(visit_order) + 1
    INTO v_next_order
    FROM route_places
    WHERE route_id = v_route_id;

    SELECT p.id
    INTO STRICT v_valid_place_id
    FROM places p
    WHERE p.city_id = v_city_id
      AND NOT EXISTS (
          SELECT 1
          FROM route_places rp
          WHERE rp.route_id = v_route_id
            AND rp.place_id = p.id
      )
    ORDER BY p.id
    LIMIT 1;

    INSERT INTO cities (name, country_code)
    VALUES ('ThemeTrail Test City', 'LT')
    RETURNING id INTO v_other_city_id;

    INSERT INTO places (
        city_id, name, description, address,
        latitude, longitude, image_url,
        image_alt, source_url
    )
    SELECT
        v_other_city_id, name, description, address,
        latitude, longitude, image_url,
        image_alt, source_url
    FROM places
    WHERE id = v_place_id
    RETURNING id INTO v_other_place_id;


    -- Test 1: Reject a place from another city.

    BEGIN
        INSERT INTO route_places (route_id, place_id, visit_order)
        VALUES (v_route_id, v_other_place_id, v_next_order);

        RAISE EXCEPTION 'FAIL: Test 1';
    EXCEPTION
        WHEN check_violation THEN
            IF SQLERRM <> 'Route and place must belong to the same city' THEN
                RAISE;
            END IF;
            RAISE NOTICE 'PASS: Test 1 - Cross-city insert rejected';
    END;


    -- Test 2: Reject a cross-city relationship update.

    BEGIN
        UPDATE route_places
        SET place_id = v_other_place_id
        WHERE route_id = v_route_id
          AND place_id = v_place_id;

        RAISE EXCEPTION 'FAIL: Test 2';
    EXCEPTION
        WHEN check_violation THEN
            IF SQLERRM <> 'Route and place must belong to the same city' THEN
                RAISE;
            END IF;
            RAISE NOTICE 'PASS: Test 2 - Cross-city update rejected';
    END;


    -- Test 3: Reject route city modification.

    BEGIN
        UPDATE routes
        SET city_id = v_other_city_id
        WHERE id = v_route_id;

        RAISE EXCEPTION 'FAIL: Test 3';
    EXCEPTION
        WHEN check_violation THEN
            IF SQLERRM <> 'Changing city_id in table routes is not allowed' THEN
                RAISE;
            END IF;
            RAISE NOTICE 'PASS: Test 3 - Route city change rejected';
    END;


    -- Test 4: Reject place city modification.

    BEGIN
        UPDATE places
        SET city_id = v_other_city_id
        WHERE id = v_place_id;

        RAISE EXCEPTION 'FAIL: Test 4';
    EXCEPTION
        WHEN check_violation THEN
            IF SQLERRM <> 'Changing city_id in table places is not allowed' THEN
                RAISE;
            END IF;
            RAISE NOTICE 'PASS: Test 4 - Place city change rejected';
    END;


    -- Test 5: Reject duplicate visit order.

    BEGIN
        INSERT INTO route_places (route_id, place_id, visit_order)
        VALUES (v_route_id, v_valid_place_id, v_visit_order);

        RAISE EXCEPTION 'FAIL: Test 5';
    EXCEPTION
        WHEN unique_violation THEN
            RAISE NOTICE 'PASS: Test 5 - Duplicate visit order rejected';
    END;


    -- Test 6: Reject invalid visit order.

    BEGIN
        INSERT INTO route_places (route_id, place_id, visit_order)
        VALUES (v_route_id, v_valid_place_id, 0);

        RAISE EXCEPTION 'FAIL: Test 6';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 6 - Invalid visit order rejected';
    END;


    -- Test 7: Reject duplicate route-place relationship.

    BEGIN
        INSERT INTO route_places (route_id, place_id, visit_order)
        VALUES (v_route_id, v_place_id, v_next_order);

        RAISE EXCEPTION 'FAIL: Test 7';
    EXCEPTION
        WHEN unique_violation THEN
            RAISE NOTICE 'PASS: Test 7 - Duplicate relationship rejected';
    END;


    -- Test 8: Accept a valid relationship.

    INSERT INTO route_places (route_id, place_id, visit_order)
    VALUES (v_route_id, v_valid_place_id, v_next_order);

    RAISE NOTICE 'PASS: Test 8 - Valid relationship accepted';

    RAISE NOTICE 'All 8 integrity tests passed successfully';

END;
$$;

ROLLBACK;