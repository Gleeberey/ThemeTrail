-- ThemeTrail migration 005: city profile (identity, description, centre coordinates and a licensed photo).
-- Apply as a database administrator after 001_multi_city_enrichment.sql and 002_importer_role.sql.
-- Idempotent.
--
-- name_ru            Russian name of the city (Wikidata label), shown by the clients
-- wikidata_id        Wikidata QID of the city; unique when set
-- description        original Russian description written from facts
-- latitude/longitude centre of the city (Wikidata P625); used for the map and for the weather forecast
-- image_*            city photograph from Wikimedia Commons with the attribution its free license requires
--
-- All columns are nullable so that existing rows stay valid until the importer fills them. The importer role
-- already has SELECT, INSERT and UPDATE on cities and the API role SELECT; no grants are needed.

BEGIN;

ALTER TABLE public.cities
    ADD COLUMN IF NOT EXISTS name_ru VARCHAR(150),
    ADD COLUMN IF NOT EXISTS wikidata_id VARCHAR(20),
    ADD COLUMN IF NOT EXISTS description TEXT,
    ADD COLUMN IF NOT EXISTS latitude NUMERIC(9, 6),
    ADD COLUMN IF NOT EXISTS longitude NUMERIC(9, 6),
    ADD COLUMN IF NOT EXISTS image_url TEXT,
    ADD COLUMN IF NOT EXISTS image_author TEXT,
    ADD COLUMN IF NOT EXISTS image_license VARCHAR(100),
    ADD COLUMN IF NOT EXISTS image_license_url TEXT,
    ADD COLUMN IF NOT EXISTS image_source_url TEXT;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'uq_city_wikidata_id'
                   AND conrelid = 'public.cities'::regclass) THEN
        ALTER TABLE public.cities ADD CONSTRAINT uq_city_wikidata_id UNIQUE (wikidata_id);
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_city_wikidata_id'
                   AND conrelid = 'public.cities'::regclass) THEN
        ALTER TABLE public.cities ADD CONSTRAINT chk_city_wikidata_id
            CHECK (wikidata_id IS NULL OR wikidata_id ~ '^Q[1-9][0-9]*$');
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_city_coordinates'
                   AND conrelid = 'public.cities'::regclass) THEN
        ALTER TABLE public.cities ADD CONSTRAINT chk_city_coordinates
            -- IS NOT NULL is explicit: a CHECK that evaluates to NULL passes, so a half pair would slip through.
            CHECK ((latitude IS NULL AND longitude IS NULL)
                   OR (latitude IS NOT NULL AND longitude IS NOT NULL
                       AND latitude BETWEEN -90 AND 90 AND longitude BETWEEN -180 AND 180));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_city_description'
                   AND conrelid = 'public.cities'::regclass) THEN
        ALTER TABLE public.cities ADD CONSTRAINT chk_city_description
            CHECK (description IS NULL OR length(btrim(description)) > 0);
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_city_image_attribution'
                   AND conrelid = 'public.cities'::regclass) THEN
        ALTER TABLE public.cities ADD CONSTRAINT chk_city_image_attribution
            CHECK ((image_url IS NULL AND image_license IS NULL AND image_source_url IS NULL
                    AND image_author IS NULL AND image_license_url IS NULL)
                   OR (image_url IS NOT NULL AND image_license IS NOT NULL AND image_source_url IS NOT NULL));
    END IF;
END;
$$;

COMMIT;
