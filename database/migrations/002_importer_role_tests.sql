-- ThemeTrail: tests for migration 002 (importer role).
-- Execute as a database administrator after 002_importer_role.sql.

BEGIN;

DO $$
DECLARE
    v_city_id INTEGER;
    v_place_id INTEGER;
    v_route_id INTEGER;
BEGIN
    -- Test 1: Privilege matrix.

    IF NOT (has_table_privilege('themetrail_importer', 'public.places', 'SELECT')
        AND has_table_privilege('themetrail_importer', 'public.places', 'INSERT')
        AND has_table_privilege('themetrail_importer', 'public.places', 'UPDATE')
        AND has_table_privilege('themetrail_importer', 'public.routes', 'INSERT')
        AND has_table_privilege('themetrail_importer', 'public.routes', 'UPDATE')
        AND has_table_privilege('themetrail_importer', 'public.cities', 'INSERT')
        AND has_table_privilege('themetrail_importer', 'public.route_places', 'INSERT')
        AND has_table_privilege('themetrail_importer', 'public.route_places', 'UPDATE')
        AND has_table_privilege('themetrail_importer', 'public.themes', 'SELECT'))
    THEN
        RAISE EXCEPTION 'FAIL: Test 1 - missing privilege';
    END IF;

    IF has_table_privilege('themetrail_importer', 'public.places', 'DELETE')
       OR has_table_privilege('themetrail_importer', 'public.routes', 'DELETE')
       OR has_table_privilege('themetrail_importer', 'public.route_places', 'DELETE')
       OR has_table_privilege('themetrail_importer', 'public.cities', 'DELETE')
       OR has_table_privilege('themetrail_importer', 'public.places', 'TRUNCATE')
       OR has_table_privilege('themetrail_importer', 'public.themes', 'INSERT')
       OR has_table_privilege('themetrail_importer', 'public.themes', 'UPDATE')
       OR has_schema_privilege('themetrail_importer', 'public', 'CREATE')
    THEN
        RAISE EXCEPTION 'FAIL: Test 1 - excessive privilege';
    END IF;

    RAISE NOTICE 'PASS: Test 1 - Importer privilege matrix is correct';

    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'themetrail_importer'
               AND (rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls))
    THEN
        RAISE EXCEPTION 'FAIL: Test 2';
    END IF;

    RAISE NOTICE 'PASS: Test 2 - Importer has no elevated attributes';
END;
$$;

SET LOCAL ROLE themetrail_importer;

DO $$
DECLARE
    v_city_id INTEGER;
    v_place_id INTEGER;
    v_route_id INTEGER;
BEGIN
    -- Test 3: Insert and update are allowed.

    INSERT INTO cities (name, country_code) VALUES ('Importer Test City', 'XX')
    RETURNING id INTO v_city_id;

    INSERT INTO places (city_id, name, description, address, wikidata_id)
    VALUES (v_city_id, 'P', 'd', 'a', 'Q999999999') RETURNING id INTO v_place_id;

    UPDATE places SET description = 'changed' WHERE id = v_place_id;

    INSERT INTO routes (city_id, theme_id, slug, title, description)
    SELECT v_city_id, id, 'r', 'r', 'r' FROM themes WHERE slug = 'history'
    RETURNING id INTO v_route_id;

    INSERT INTO route_places (route_id, place_id, visit_order) VALUES (v_route_id, v_place_id, 1);
    UPDATE route_places SET visit_order = 10001 WHERE route_id = v_route_id;

    RAISE NOTICE 'PASS: Test 3 - Insert and update allowed';


    -- Test 4: Delete is denied.

    BEGIN
        DELETE FROM route_places WHERE route_id = v_route_id;
        RAISE EXCEPTION 'FAIL: Test 4';
    EXCEPTION
        WHEN insufficient_privilege THEN
            RAISE NOTICE 'PASS: Test 4 - Delete denied';
    END;


    -- Test 5: Writing themes is denied.

    BEGIN
        UPDATE themes SET name = 'x' WHERE slug = 'history';
        RAISE EXCEPTION 'FAIL: Test 5';
    EXCEPTION
        WHEN insufficient_privilege THEN
            RAISE NOTICE 'PASS: Test 5 - Theme update denied';
    END;


    -- Test 6: DDL is denied.

    BEGIN
        CREATE TABLE public.importer_should_not_create (id INTEGER);
        RAISE EXCEPTION 'FAIL: Test 6';
    EXCEPTION
        WHEN insufficient_privilege THEN
            RAISE NOTICE 'PASS: Test 6 - DDL denied';
    END;

    RAISE NOTICE 'All 6 importer role tests passed successfully';
END;
$$;

ROLLBACK;
