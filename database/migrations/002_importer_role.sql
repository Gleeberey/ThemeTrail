-- ThemeTrail migration 002: least-privilege role for the data importer.
-- Apply as a database administrator after 001_multi_city_enrichment.sql.
-- Idempotent. The role has no password and cannot log in until the administrator runs
--   ALTER ROLE themetrail_importer PASSWORD '<secret>';
-- (do not commit the password).
--
-- Privileges: SELECT on all catalog tables; INSERT and UPDATE on cities, routes, places and
-- route_places. No DELETE, no TRUNCATE, no DDL, no write access to themes.
-- The API role themetrail_app stays read-only.

BEGIN;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'themetrail_importer') THEN
        CREATE ROLE themetrail_importer
            WITH LOGIN
            NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
    END IF;
END;
$$;

DO $$
BEGIN
    EXECUTE format('GRANT CONNECT ON DATABASE %I TO themetrail_importer', current_database());
END;
$$;

GRANT USAGE ON SCHEMA public TO themetrail_importer;

GRANT SELECT ON TABLE
    public.cities,
    public.themes,
    public.routes,
    public.places,
    public.route_places
TO themetrail_importer;

GRANT INSERT, UPDATE ON TABLE
    public.cities,
    public.routes,
    public.places,
    public.route_places
TO themetrail_importer;

COMMIT;
