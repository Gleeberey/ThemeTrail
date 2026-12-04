
-- ThemeTrail: demonstration and verification queries.


-- 1. Count records in all database tables.

SELECT 'cities' AS table_name, COUNT(*) AS record_count
FROM cities
UNION ALL
SELECT 'themes', COUNT(*) FROM themes
UNION ALL
SELECT 'routes', COUNT(*) FROM routes
UNION ALL
SELECT 'places', COUNT(*) FROM places
UNION ALL
SELECT 'route_places', COUNT(*) FROM route_places;


-- 2. List available routes with their cities,
-- themes and number of places.

SELECT
    c.name AS city,
    t.name AS theme,
    r.title AS route,
    r.duration_minutes,
    COUNT(rp.place_id) AS place_count
FROM routes r
JOIN cities c ON c.id = r.city_id
JOIN themes t ON t.id = r.theme_id
LEFT JOIN route_places rp ON rp.route_id = r.id
GROUP BY
    r.id,
    c.name,
    t.name,
    r.title,
    r.duration_minutes
ORDER BY c.name, t.name, r.title;


-- 3. List route places in their recommended visit order.

SELECT
    c.name AS city,
    r.title AS route,
    rp.visit_order,
    p.name AS place,
    p.address,
    p.latitude,
    p.longitude
FROM route_places rp
JOIN routes r ON r.id = rp.route_id
JOIN places p ON p.id = rp.place_id
JOIN cities c ON c.id = r.city_id
ORDER BY c.name, r.title, rp.visit_order;


-- 4. Check for route-place city mismatches.
-- Expected result: zero rows.

SELECT
    r.title AS route,
    p.name AS place,
    r.city_id AS route_city_id,
    p.city_id AS place_city_id
FROM route_places rp
JOIN routes r ON r.id = rp.route_id
JOIN places p ON p.id = rp.place_id
WHERE r.city_id IS DISTINCT FROM p.city_id;


-- 5. Verify installed integrity triggers.

SELECT
    event_object_table AS table_name,
    trigger_name,
    event_manipulation AS event,
    action_timing AS timing
FROM information_schema.triggers
WHERE trigger_schema = 'public'
ORDER BY table_name, trigger_name, event;
