
-- ThemeTrail: database views.
-- Provides reusable queries for the application catalog.
-- Execute after schema.sql and access_control.sql.

BEGIN;


-- 1. Route catalog view.

CREATE OR REPLACE VIEW public.v_route_catalog
WITH (security_invoker = true)
AS
SELECT
    r.id AS route_id,
    c.id AS city_id,
    c.name AS city_name,
    c.country_code,
    t.id AS theme_id,
    t.slug AS theme_slug,
    t.name AS theme_name,
    t.icon AS theme_icon,
    r.slug AS route_slug,
    r.title,
    r.subtitle,
    r.description,
    r.image_url,
    r.duration_minutes,
    COUNT(rp.place_id) AS place_count
FROM routes r
JOIN cities c ON c.id = r.city_id
JOIN themes t ON t.id = r.theme_id
LEFT JOIN route_places rp ON rp.route_id = r.id
GROUP BY r.id, c.id, t.id;


-- 2. Route details view.

CREATE OR REPLACE VIEW public.v_route_details
WITH (security_invoker = true)
AS
SELECT
    r.id AS route_id,
    r.title AS route_title,
    r.city_id,
    p.id AS place_id,
    rp.visit_order,
    p.name AS place_name,
    p.description AS place_description,
    p.address,
    p.latitude,
    p.longitude,
    p.image_url,
    p.image_alt,
    p.source_url
FROM route_places rp
JOIN routes r ON r.id = rp.route_id
JOIN places p ON p.id = rp.place_id;


-- 3. Grant read access to the application role.

GRANT SELECT ON
    public.v_route_catalog,
    public.v_route_details
TO themetrail_app;


COMMIT;
