-- ThemeTrail: database access control.
-- Apply as a database administrator.

BEGIN;

CREATE ROLE themetrail_app
    WITH LOGIN
    NOSUPERUSER
    NOCREATEDB
    NOCREATEROLE
    NOREPLICATION
    NOBYPASSRLS;

GRANT CONNECT ON DATABASE themetrail
TO themetrail_app;

GRANT USAGE ON SCHEMA public
TO themetrail_app;

GRANT SELECT ON TABLE
    public.cities,
    public.themes,
    public.routes,
    public.places,
    public.route_places
TO themetrail_app;

COMMIT;