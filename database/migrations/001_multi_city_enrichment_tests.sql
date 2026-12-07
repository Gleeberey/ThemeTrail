-- ThemeTrail: tests for migration 001 (multi-city enrichment).
-- Execute as a database administrator after 001_multi_city_enrichment.sql.

BEGIN;

DO $$
DECLARE
    v_city_id INTEGER;
BEGIN
    -- Test 1: New columns exist.

    IF (SELECT COUNT(*) FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'places'
          AND column_name IN ('wikidata_id', 'image_author', 'image_license',
                              'image_license_url', 'image_source_url',
                              'latitude', 'longitude')) <> 7
    THEN
        RAISE EXCEPTION 'FAIL: Test 1 - places columns';
    END IF;

    IF (SELECT COUNT(*) FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'routes'
          AND column_name IN ('distance_meters', 'image_author', 'image_license',
                              'image_license_url', 'image_source_url')) <> 5
    THEN
        RAISE EXCEPTION 'FAIL: Test 1 - routes columns';
    END IF;

    RAISE NOTICE 'PASS: Test 1 - New columns exist';


    INSERT INTO cities (name, country_code) VALUES ('Migration Test City', 'XX')
    RETURNING id INTO v_city_id;


    -- Test 2: Valid enriched place is accepted.

    INSERT INTO places (city_id, name, description, address, latitude, longitude,
                        wikidata_id, image_url, image_license, image_source_url)
    VALUES (v_city_id, 'P1', 'd', 'a', 54.5, 25.5, 'Q111',
            'https://example.org/i.jpg', 'CC BY-SA 4.0', 'https://example.org/page');

    RAISE NOTICE 'PASS: Test 2 - Enriched place accepted';


    -- Test 3: Duplicate Wikidata id is rejected.

    BEGIN
        INSERT INTO places (city_id, name, description, address, wikidata_id)
        VALUES (v_city_id, 'P2', 'd', 'a', 'Q111');
        RAISE EXCEPTION 'FAIL: Test 3';
    EXCEPTION
        WHEN unique_violation THEN
            RAISE NOTICE 'PASS: Test 3 - Duplicate Wikidata id rejected';
    END;


    -- Test 4: Malformed Wikidata id is rejected.

    BEGIN
        INSERT INTO places (city_id, name, description, address, wikidata_id)
        VALUES (v_city_id, 'P3', 'd', 'a', 'X12');
        RAISE EXCEPTION 'FAIL: Test 4';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 4 - Malformed Wikidata id rejected';
    END;


    -- Test 5: Multiple places without Wikidata id are allowed (legacy rows).

    INSERT INTO places (city_id, name, description, address)
    VALUES (v_city_id, 'L1', 'd', 'a'), (v_city_id, 'L2', 'd', 'a');

    RAISE NOTICE 'PASS: Test 5 - NULL Wikidata ids are not unique-constrained';


    -- Test 6: Coordinates outside the valid range are rejected.

    BEGIN
        INSERT INTO places (city_id, name, description, address, latitude, longitude)
        VALUES (v_city_id, 'P4', 'd', 'a', 91, 10);
        RAISE EXCEPTION 'FAIL: Test 6a';
    EXCEPTION
        WHEN check_violation THEN NULL;
    END;

    BEGIN
        INSERT INTO places (city_id, name, description, address, latitude, longitude)
        VALUES (v_city_id, 'P5', 'd', 'a', 10, 181);
        RAISE EXCEPTION 'FAIL: Test 6b';
    EXCEPTION
        WHEN check_violation THEN NULL;
    END;

    BEGIN
        INSERT INTO places (city_id, name, description, address, latitude)
        VALUES (v_city_id, 'P6', 'd', 'a', 10);
        RAISE EXCEPTION 'FAIL: Test 6c';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 6 - Invalid coordinates rejected';
    END;


    -- Test 7: A licensed image must have a source page.

    BEGIN
        INSERT INTO places (city_id, name, description, address, image_url, image_license)
        VALUES (v_city_id, 'P7', 'd', 'a', 'https://example.org/i.jpg', 'CC BY 4.0');
        RAISE EXCEPTION 'FAIL: Test 7';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 7 - Licensed image without source rejected';
    END;


    -- Test 8: Route distance must be positive; attribution rule applies to routes.

    BEGIN
        INSERT INTO routes (city_id, theme_id, slug, title, description, distance_meters)
        SELECT v_city_id, id, 'x', 'x', 'x', 0 FROM themes LIMIT 1;
        RAISE EXCEPTION 'FAIL: Test 8a';
    EXCEPTION
        WHEN check_violation THEN NULL;
    END;

    BEGIN
        INSERT INTO routes (city_id, theme_id, slug, title, description, image_license)
        SELECT v_city_id, id, 'y', 'y', 'y', 'CC0' FROM themes LIMIT 1;
        RAISE EXCEPTION 'FAIL: Test 8b';
    EXCEPTION
        WHEN check_violation THEN
            RAISE NOTICE 'PASS: Test 8 - Route distance and attribution rules enforced';
    END;


    -- Test 9: Theme names are neutral (no city name).

    IF EXISTS (SELECT 1 FROM themes WHERE name ~* 'Вильнюс|Vilnius')
       OR (SELECT name FROM themes WHERE slug = 'heritage') <> 'Наследие и память'
    THEN
        RAISE EXCEPTION 'FAIL: Test 9';
    END IF;

    RAISE NOTICE 'PASS: Test 9 - Theme names are neutral';


    -- Test 10: Views expose the new columns and keep security_invoker.

    IF (SELECT COUNT(*) FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'v_route_details'
          AND column_name IN ('wikidata_id', 'image_author', 'image_license',
                              'image_license_url', 'image_source_url')) <> 5
       OR (SELECT COUNT(*) FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'v_route_catalog'
          AND column_name IN ('distance_meters', 'image_author', 'image_license',
                              'image_license_url', 'image_source_url')) <> 5
    THEN
        RAISE EXCEPTION 'FAIL: Test 10 - view columns';
    END IF;

    IF (SELECT COUNT(*) FROM pg_class
        WHERE relname IN ('v_route_catalog', 'v_route_details')
          AND 'security_invoker=true' = ANY (reloptions)) <> 2
    THEN
        RAISE EXCEPTION 'FAIL: Test 10 - security_invoker';
    END IF;

    RAISE NOTICE 'PASS: Test 10 - Views extended and security_invoker kept';


    -- Test 11: The API role can still read the views and nothing else changed for it.

    IF NOT has_table_privilege('themetrail_app', 'public.v_route_catalog', 'SELECT')
       OR NOT has_table_privilege('themetrail_app', 'public.v_route_details', 'SELECT')
       OR has_table_privilege('themetrail_app', 'public.places', 'INSERT')
       OR has_table_privilege('themetrail_app', 'public.places', 'UPDATE')
       OR has_table_privilege('themetrail_app', 'public.places', 'DELETE')
    THEN
        RAISE EXCEPTION 'FAIL: Test 11';
    END IF;

    RAISE NOTICE 'PASS: Test 11 - API role remains read-only';

    RAISE NOTICE 'All 11 migration 001 tests passed successfully';
END;
$$;

ROLLBACK;
