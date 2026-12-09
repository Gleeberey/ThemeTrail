-- ThemeTrail: tests for migration 005 (city profile).
-- Execute as a database administrator after 005_city_profile.sql. Every change is rolled back.

BEGIN;

DO $$
DECLARE
    v_city_id INTEGER;
BEGIN
    -- Test 1: the profile columns exist.
    IF (SELECT COUNT(*) FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = 'cities'
          AND column_name IN ('name_ru', 'wikidata_id', 'description', 'latitude', 'longitude', 'image_url',
                              'image_author', 'image_license', 'image_license_url', 'image_source_url')) <> 10
    THEN
        RAISE EXCEPTION 'FAIL: Test 1 - city profile columns';
    END IF;
    RAISE NOTICE 'PASS: Test 1 - City profile columns exist';

    -- Test 2: a complete profile is accepted.
    INSERT INTO cities (name, country_code, name_ru, wikidata_id, description, latitude, longitude,
                        image_url, image_author, image_license, image_license_url, image_source_url)
    VALUES ('Profile Test City', 'XX', 'Тестоград', 'Q999999991', 'Описание.', 54.5, 25.3,
            'https://upload.wikimedia.org/x.jpg', 'Author', 'CC BY-SA 4.0',
            'https://creativecommons.org/licenses/by-sa/4.0', 'https://commons.wikimedia.org/wiki/File:X.jpg')
    RETURNING id INTO v_city_id;
    RAISE NOTICE 'PASS: Test 2 - Complete profile accepted';

    -- Test 3: a duplicate Wikidata id is rejected.
    BEGIN
        INSERT INTO cities (name, country_code, wikidata_id) VALUES ('Profile Test City 2', 'XX', 'Q999999991');
        RAISE EXCEPTION 'FAIL: Test 3 - duplicate wikidata_id accepted';
    EXCEPTION WHEN unique_violation THEN
        RAISE NOTICE 'PASS: Test 3 - Duplicate city QID rejected';
    END;

    -- Test 4: a malformed Wikidata id is rejected.
    BEGIN
        UPDATE cities SET wikidata_id = 'X12' WHERE id = v_city_id;
        RAISE EXCEPTION 'FAIL: Test 4 - malformed wikidata_id accepted';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'PASS: Test 4 - Malformed city QID rejected';
    END;

    -- Test 5: half a coordinate pair and out-of-range values are rejected.
    BEGIN
        UPDATE cities SET longitude = NULL WHERE id = v_city_id;
        RAISE EXCEPTION 'FAIL: Test 5 - half coordinate pair accepted';
    EXCEPTION WHEN check_violation THEN
        NULL;
    END;
    BEGIN
        UPDATE cities SET latitude = 91 WHERE id = v_city_id;
        RAISE EXCEPTION 'FAIL: Test 5 - latitude 91 accepted';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'PASS: Test 5 - Invalid coordinates rejected';
    END;

    -- Test 6: an image without license or source is rejected.
    BEGIN
        UPDATE cities SET image_license = NULL WHERE id = v_city_id;
        RAISE EXCEPTION 'FAIL: Test 6 - image without license accepted';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'PASS: Test 6 - Image without attribution rejected';
    END;

    -- Test 7: a blank description is rejected.
    BEGIN
        UPDATE cities SET description = '   ' WHERE id = v_city_id;
        RAISE EXCEPTION 'FAIL: Test 7 - blank description accepted';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'PASS: Test 7 - Blank description rejected';
    END;

    -- Test 8: a city without a profile stays valid (existing rows before the import).
    INSERT INTO cities (name, country_code) VALUES ('Profile Test City 3', 'XX');
    RAISE NOTICE 'PASS: Test 8 - City without profile accepted';
    RAISE NOTICE 'All 8 city profile tests passed';
END;
$$;

ROLLBACK;
