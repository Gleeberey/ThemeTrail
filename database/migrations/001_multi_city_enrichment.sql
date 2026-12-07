-- ThemeTrail migration 001: multi-city catalog enrichment.
-- Apply as a database administrator AFTER schema.sql, seed.sql, integrity.sql,
-- access_control.sql, views.sql and procedures.sql. The script is idempotent:
-- running it twice leaves the database unchanged.
--
-- Adds:
--   places.wikidata_id, image attribution columns (author, license, license URL, source page)
--   routes.distance_meters and image attribution columns
--   neutral (city independent) theme names
--   indexes for city based lookups
--   the new columns appended to v_route_catalog and v_route_details (security_invoker kept)
--
-- places.latitude / longitude / address / image_url / source_url already exist in schema.sql
-- with range CHECK constraints; ADD COLUMN IF NOT EXISTS keeps this script safe on any base.

BEGIN;

-- 1. Places: coordinates (no-op when schema.sql already created them).

ALTER TABLE public.places
    ADD COLUMN IF NOT EXISTS latitude NUMERIC(9,6),
    ADD COLUMN IF NOT EXISTS longitude NUMERIC(9,6);

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_latitude'
                   AND conrelid = 'public.places'::regclass) THEN
        ALTER TABLE public.places
            ADD CONSTRAINT chk_latitude CHECK (latitude BETWEEN -90 AND 90);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_longitude'
                   AND conrelid = 'public.places'::regclass) THEN
        ALTER TABLE public.places
            ADD CONSTRAINT chk_longitude CHECK (longitude BETWEEN -180 AND 180);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_coordinates_pair'
                   AND conrelid = 'public.places'::regclass) THEN
        ALTER TABLE public.places
            ADD CONSTRAINT chk_coordinates_pair CHECK (
                (latitude IS NULL AND longitude IS NULL)
                OR (latitude IS NOT NULL AND longitude IS NOT NULL));
    END IF;
END;
$$;


-- 2. Places: Wikidata identifier and image attribution.

ALTER TABLE public.places
    ADD COLUMN IF NOT EXISTS wikidata_id VARCHAR(20),
    ADD COLUMN IF NOT EXISTS image_author TEXT,
    ADD COLUMN IF NOT EXISTS image_license VARCHAR(100),
    ADD COLUMN IF NOT EXISTS image_license_url TEXT,
    ADD COLUMN IF NOT EXISTS image_source_url TEXT;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_place_wikidata_id'
                   AND conrelid = 'public.places'::regclass) THEN
        ALTER TABLE public.places
            ADD CONSTRAINT chk_place_wikidata_id
            CHECK (wikidata_id IS NULL OR wikidata_id ~ '^Q[1-9][0-9]*$');
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'uq_place_wikidata_id'
                   AND conrelid = 'public.places'::regclass) THEN
        ALTER TABLE public.places
            ADD CONSTRAINT uq_place_wikidata_id UNIQUE (wikidata_id);
    END IF;
    -- An image that carries a license must link to its source page.
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_place_image_attribution'
                   AND conrelid = 'public.places'::regclass) THEN
        ALTER TABLE public.places
            ADD CONSTRAINT chk_place_image_attribution
            CHECK (image_license IS NULL
                   OR (image_url IS NOT NULL AND image_source_url IS NOT NULL));
    END IF;
END;
$$;


-- 3. Routes: distance and image attribution.

ALTER TABLE public.routes
    ADD COLUMN IF NOT EXISTS distance_meters INTEGER,
    ADD COLUMN IF NOT EXISTS image_author TEXT,
    ADD COLUMN IF NOT EXISTS image_license VARCHAR(100),
    ADD COLUMN IF NOT EXISTS image_license_url TEXT,
    ADD COLUMN IF NOT EXISTS image_source_url TEXT;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_route_distance'
                   AND conrelid = 'public.routes'::regclass) THEN
        ALTER TABLE public.routes
            ADD CONSTRAINT chk_route_distance CHECK (distance_meters > 0);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'chk_route_image_attribution'
                   AND conrelid = 'public.routes'::regclass) THEN
        ALTER TABLE public.routes
            ADD CONSTRAINT chk_route_image_attribution
            CHECK (image_license IS NULL
                   OR (image_url IS NOT NULL AND image_source_url IS NOT NULL));
    END IF;
END;
$$;


-- 4. Indexes for city based lookups.

CREATE INDEX IF NOT EXISTS idx_routes_city_id ON public.routes(city_id);
CREATE INDEX IF NOT EXISTS idx_places_city_id ON public.places(city_id);


-- 5. Neutral theme names (the original names mentioned Vilnius).

UPDATE public.themes SET
    name = 'История',
    description = 'Исторический центр города: соборы, замки, площади и места, с которых начиналась городская жизнь'
WHERE slug = 'history' AND name <> 'История';

UPDATE public.themes SET
    name = 'Архитектура',
    description = 'Выдающиеся здания разных эпох: от барокко и модерна до модернизма XX века'
WHERE slug = 'architecture' AND name <> 'Архитектура';

UPDATE public.themes SET
    name = 'Наследие и память',
    description = 'Еврейское наследие, мемориалы и места исторической памяти'
WHERE slug = 'heritage' AND name <> 'Наследие и память';


-- 6. Views: new columns are appended, security_invoker is kept.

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
    COUNT(rp.place_id) AS place_count,
    r.distance_meters,
    r.image_author,
    r.image_license,
    r.image_license_url,
    r.image_source_url
FROM routes r
JOIN cities c ON c.id = r.city_id
JOIN themes t ON t.id = r.theme_id
LEFT JOIN route_places rp ON rp.route_id = r.id
GROUP BY r.id, c.id, t.id;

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
    p.source_url,
    p.wikidata_id,
    p.image_author,
    p.image_license,
    p.image_license_url,
    p.image_source_url
FROM route_places rp
JOIN routes r ON r.id = rp.route_id
JOIN places p ON p.id = rp.place_id;

GRANT SELECT ON
    public.v_route_catalog,
    public.v_route_details
TO themetrail_app;

COMMIT;
