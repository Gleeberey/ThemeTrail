-- ThemeTrail migration 007: when the data of a place was last checked against its sources (NFR-06).
-- Apply as a database administrator after 006_content_translations.sql. Idempotent.
--
-- data_checked_at  time the importer fetched the place's data from Wikidata and Wikimedia Commons (the
--                  fetchedAtUtc of the catalog snapshot it imported). NULL when unknown: rows that the importer
--                  does not manage are never given an invented date.
--
-- The importer role already has SELECT, INSERT and UPDATE on places and the API role SELECT; no grants are needed.

BEGIN;

ALTER TABLE public.places
    ADD COLUMN IF NOT EXISTS data_checked_at TIMESTAMPTZ;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_place_data_checked_at'
                   AND conrelid = 'public.places'::regclass) THEN
        ALTER TABLE public.places ADD CONSTRAINT chk_place_data_checked_at
            CHECK (data_checked_at IS NULL OR data_checked_at >= TIMESTAMPTZ '2000-01-01 00:00:00+00');
    END IF;
END;
$$;

COMMIT;
