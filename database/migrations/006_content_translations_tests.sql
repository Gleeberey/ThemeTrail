-- ThemeTrail: tests for migration 006 (content translations).
-- Execute as a database administrator after 006_content_translations.sql. Every change is rolled back.

BEGIN;

DO $$
DECLARE
    v_city_id INTEGER;
    v_theme_id INTEGER;
    v_route_id INTEGER;
    v_place_id INTEGER;
BEGIN
    -- Test 1: the four translation tables exist.
    IF (SELECT COUNT(*) FROM information_schema.tables
        WHERE table_schema = 'public'
          AND table_name IN ('city_translations', 'theme_translations', 'route_translations', 'place_translations')) <> 4
    THEN
        RAISE EXCEPTION 'FAIL: Test 1 - translation tables';
    END IF;
    RAISE NOTICE 'PASS: Test 1 - Translation tables exist';

    INSERT INTO cities (name, country_code) VALUES ('Translation Test City', 'XX') RETURNING id INTO v_city_id;
    INSERT INTO themes (slug, name) VALUES ('translation-test', 'Тест') RETURNING id INTO v_theme_id;
    INSERT INTO routes (city_id, theme_id, slug, title, description)
    VALUES (v_city_id, v_theme_id, 'translation-test', 'Маршрут', 'Описание.') RETURNING id INTO v_route_id;
    INSERT INTO places (city_id, name, description, address)
    VALUES (v_city_id, 'Место', 'Описание.', 'Адрес') RETURNING id INTO v_place_id;

    -- Test 2: valid translations are accepted.
    INSERT INTO city_translations (city_id, locale, name, name_source, description, description_source)
    VALUES (v_city_id, 'en', 'Test City', 'wikidata', 'A city.', 'ai-assisted');
    INSERT INTO theme_translations (theme_id, locale, name, source) VALUES (v_theme_id, 'de', 'Test', 'ai-assisted');
    INSERT INTO route_translations (route_id, locale, title, subtitle, description, source)
    VALUES (v_route_id, 'lt', 'Maršrutas', NULL, 'Aprašymas.', 'ai-assisted');
    INSERT INTO place_translations (place_id, locale, name, name_source) VALUES (v_place_id, 'pl', 'Miejsce', 'wikidata');
    RAISE NOTICE 'PASS: Test 2 - Valid translations accepted';

    -- Test 3: one row per entity and locale.
    BEGIN
        INSERT INTO place_translations (place_id, locale, name, name_source) VALUES (v_place_id, 'pl', 'Inne', 'curated');
        RAISE EXCEPTION 'FAIL: Test 3 - duplicate locale accepted';
    EXCEPTION WHEN unique_violation THEN
        RAISE NOTICE 'PASS: Test 3 - Duplicate locale rejected';
    END;

    -- Test 4: the base language and unknown locales are rejected.
    BEGIN
        INSERT INTO place_translations (place_id, locale, name, name_source) VALUES (v_place_id, 'ru', 'Место', 'curated');
        RAISE EXCEPTION 'FAIL: Test 4 - base locale accepted';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'PASS: Test 4a - Base locale rejected';
    END;
    BEGIN
        INSERT INTO place_translations (place_id, locale, name, name_source) VALUES (v_place_id, 'xx', 'X', 'curated');
        RAISE EXCEPTION 'FAIL: Test 4 - unknown locale accepted';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'PASS: Test 4b - Unknown locale rejected';
    END;

    -- Test 5: unknown sources and blank texts are rejected.
    BEGIN
        INSERT INTO place_translations (place_id, locale, name, name_source) VALUES (v_place_id, 'fr', 'Lieu', 'guess');
        RAISE EXCEPTION 'FAIL: Test 5 - unknown source accepted';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'PASS: Test 5a - Unknown source rejected';
    END;
    BEGIN
        INSERT INTO route_translations (route_id, locale, title, description, source)
        VALUES (v_route_id, 'fr', '  ', 'Description.', 'curated');
        RAISE EXCEPTION 'FAIL: Test 5 - blank title accepted';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'PASS: Test 5b - Blank title rejected';
    END;
    BEGIN
        INSERT INTO place_translations (place_id, locale, name, name_source) VALUES (v_place_id, 'it', 'Luogo', NULL);
        RAISE EXCEPTION 'FAIL: Test 5 - text without a source accepted';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'PASS: Test 5c - Text without a source rejected';
    END;
    BEGIN
        INSERT INTO place_translations (place_id, locale) VALUES (v_place_id, 'es');
        RAISE EXCEPTION 'FAIL: Test 5 - empty translation accepted';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'PASS: Test 5d - Empty translation rejected';
    END;

    -- Test 6: translations follow their parent.
    DELETE FROM route_translations WHERE route_id = v_route_id;
    DELETE FROM routes WHERE id = v_route_id;
    DELETE FROM places WHERE id = v_place_id;
    IF EXISTS (SELECT 1 FROM place_translations WHERE place_id = v_place_id) THEN
        RAISE EXCEPTION 'FAIL: Test 6 - orphan translation';
    END IF;
    RAISE NOTICE 'PASS: Test 6 - Translations are deleted with their parent';

    -- Test 7: the API role reads and the importer role writes the translations.
    IF NOT has_table_privilege('themetrail_app', 'public.place_translations', 'SELECT')
       OR has_table_privilege('themetrail_app', 'public.place_translations', 'INSERT') THEN
        RAISE EXCEPTION 'FAIL: Test 7 - API role privileges';
    END IF;
    IF NOT has_table_privilege('themetrail_importer', 'public.route_translations', 'DELETE')
       OR NOT has_table_privilege('themetrail_importer', 'public.city_translations', 'INSERT') THEN
        RAISE EXCEPTION 'FAIL: Test 7 - importer role privileges';
    END IF;
    RAISE NOTICE 'PASS: Test 7 - Role privileges';
END;
$$;

ROLLBACK;
