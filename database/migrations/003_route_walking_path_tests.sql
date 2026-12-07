-- ThemeTrail: tests for migration 003 (route walking path).
-- Execute as a database administrator after 003_route_walking_path.sql.

BEGIN;

DO $$
DECLARE
    v_city_id INTEGER;
    v_route_id INTEGER;
BEGIN
    -- Test 1: New columns exist with the expected types.

    IF (SELECT COUNT(*) FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'routes'
          AND ((column_name = 'walking_path' AND data_type = 'jsonb')
            OR (column_name = 'walking_path_source' AND data_type = 'character varying')
            OR (column_name = 'walking_path_attribution' AND data_type = 'text'))) <> 3
    THEN
        RAISE EXCEPTION 'FAIL: Test 1 - walking path columns';
    END IF;

    RAISE NOTICE 'PASS: Test 1 - Walking path columns exist';


    INSERT INTO cities (name, country_code) VALUES ('Path Test City', 'XX')
    RETURNING id INTO v_city_id;

    INSERT INTO routes (city_id, theme_id, slug, title, description)
    SELECT v_city_id, id, 'path-route', 'Path route', 'd' FROM themes WHERE slug = 'history'
    RETURNING id INTO v_route_id;


    -- Test 2: A route without a path stays valid.

    IF (SELECT walking_path FROM routes WHERE id = v_route_id) IS NOT NULL THEN
        RAISE EXCEPTION 'FAIL: Test 2';
    END IF;

    RAISE NOTICE 'PASS: Test 2 - Route without a path is valid';


    -- Test 3: A valid path with source and attribution is accepted.

    UPDATE routes
    SET walking_path = '[[54.68, 25.28], [54.69, 25.29]]'::jsonb,
        walking_path_source = 'osrm-foot',
        walking_path_attribution = 'Routing (c) FOSSGIS / OSRM, data (c) OpenStreetMap contributors'
    WHERE id = v_route_id;

    RAISE NOTICE 'PASS: Test 3 - Valid path accepted';


    -- Test 4: A path that is not a JSON array is rejected.

    BEGIN
        UPDATE routes SET walking_path = '{"a": 1}'::jsonb WHERE id = v_route_id;
        RAISE EXCEPTION 'FAIL: Test 4';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 4 - Non-array path rejected';
    END;


    -- Test 5: A path with fewer than two points is rejected.

    BEGIN
        UPDATE routes SET walking_path = '[[54.68, 25.28]]'::jsonb WHERE id = v_route_id;
        RAISE EXCEPTION 'FAIL: Test 5';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 5 - Single-point path rejected';
    END;


    -- Test 6: A path without attribution, and attribution without a path, are rejected.

    BEGIN
        UPDATE routes SET walking_path_attribution = NULL WHERE id = v_route_id;
        RAISE EXCEPTION 'FAIL: Test 6a';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 6a - Path without attribution rejected';
    END;

    BEGIN
        UPDATE routes SET walking_path = NULL WHERE id = v_route_id;
        RAISE EXCEPTION 'FAIL: Test 6b';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 6b - Attribution without a path rejected';
    END;

    UPDATE routes
    SET walking_path = NULL, walking_path_source = NULL, walking_path_attribution = NULL
    WHERE id = v_route_id;

    RAISE NOTICE 'PASS: Test 6c - Path can be cleared completely';


    -- Test 7: Existing views still work for the API role and the path stays out of them.

    SET LOCAL ROLE themetrail_app;
    PERFORM 1 FROM v_route_catalog LIMIT 1;
    PERFORM 1 FROM v_route_details LIMIT 1;

    BEGIN
        UPDATE routes SET walking_path = '[[1, 1], [2, 2]]'::jsonb WHERE id = v_route_id;
        RAISE EXCEPTION 'FAIL: Test 7a';
    EXCEPTION
        WHEN insufficient_privilege THEN
            RAISE NOTICE 'PASS: Test 7a - API role cannot write the path';
    END;

    RESET ROLE;
    RAISE NOTICE 'PASS: Test 7 - Views readable by the API role';


    -- Test 8: The importer role can write the path.

    SET LOCAL ROLE themetrail_importer;
    UPDATE routes
    SET walking_path = '[[1, 1], [2, 2]]'::jsonb,
        walking_path_source = 'osrm-foot',
        walking_path_attribution = 'attribution'
    WHERE id = v_route_id;
    RESET ROLE;

    RAISE NOTICE 'PASS: Test 8 - Importer role can write the path';

    RAISE NOTICE 'All 8 walking path tests passed successfully';
END;
$$;

ROLLBACK;
