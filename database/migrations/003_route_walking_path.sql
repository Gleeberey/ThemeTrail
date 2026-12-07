-- ThemeTrail migration 003: real walking path of a route.
-- Apply as a database administrator after 001_multi_city_enrichment.sql and 002_importer_role.sql.
-- Idempotent.
--
-- walking_path              jsonb array of [latitude, longitude] pairs (the polyline through the ordered stops),
--                           computed once at catalog build time by the data importer (not at request time)
-- walking_path_source       routing engine that produced the path (for example 'osrm-foot')
-- walking_path_attribution  attribution text that clients must show next to the path
--
-- The three columns are either all NULL or all set. The existing views are not changed: the path is large
-- and is read by the API directly from the routes table. The importer role already has UPDATE on routes and
-- the API role stays read-only; no grants are needed.

BEGIN;

ALTER TABLE public.routes
    ADD COLUMN IF NOT EXISTS walking_path JSONB,
    ADD COLUMN IF NOT EXISTS walking_path_source VARCHAR(50),
    ADD COLUMN IF NOT EXISTS walking_path_attribution TEXT;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_route_walking_path_array'
                   AND conrelid = 'public.routes'::regclass) THEN
        ALTER TABLE public.routes
            ADD CONSTRAINT chk_route_walking_path_array
            CHECK (walking_path IS NULL
                   OR (jsonb_typeof(walking_path) = 'array' AND jsonb_array_length(walking_path) >= 2));
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_route_walking_path_attribution'
                   AND conrelid = 'public.routes'::regclass) THEN
        ALTER TABLE public.routes
            ADD CONSTRAINT chk_route_walking_path_attribution
            CHECK ((walking_path IS NULL AND walking_path_source IS NULL AND walking_path_attribution IS NULL)
                   OR (walking_path IS NOT NULL
                       AND COALESCE(length(btrim(walking_path_source)), 0) > 0
                       AND COALESCE(length(btrim(walking_path_attribution)), 0) > 0));
    END IF;
END;
$$;

COMMIT;
