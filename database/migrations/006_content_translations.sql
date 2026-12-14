-- ThemeTrail migration 006: translations of the catalogue content.
-- Apply as a database administrator after 002_importer_role.sql and 005_city_profile.sql. Idempotent.
--
-- The catalogue is written in Russian; Russian stays in the base tables and is the fallback for every field.
-- These tables hold the other interface languages. A missing row, or a NULL optional column, means "not
-- translated": the API then serves the Russian text and says so (no text is ever invented on the fly).
--
-- locale  one of the interface languages except the base language: en, lt, pl, de, it, fr, es
-- source  where the text comes from (cities and places keep it per field: name_source, description_source):
--           wikidata     a Wikidata label (CC0), e.g. the name of a place in that language
--           ai-assisted  translated from the Russian original with the help of an AI tool
--           curated      written or checked by a person
--
-- Rows follow their parent (ON DELETE CASCADE). The importer role may replace translations, so it gets
-- SELECT, INSERT, UPDATE and DELETE on these tables only; the API role reads them.

BEGIN;

CREATE TABLE IF NOT EXISTS public.city_translations (
    city_id INTEGER NOT NULL REFERENCES public.cities (id) ON DELETE CASCADE,
    locale VARCHAR(5) NOT NULL,
    name VARCHAR(150),
    name_source VARCHAR(20),
    description TEXT,
    description_source VARCHAR(20),
    CONSTRAINT pk_city_translations PRIMARY KEY (city_id, locale)
);

CREATE TABLE IF NOT EXISTS public.theme_translations (
    theme_id INTEGER NOT NULL REFERENCES public.themes (id) ON DELETE CASCADE,
    locale VARCHAR(5) NOT NULL,
    name VARCHAR(150) NOT NULL,
    description TEXT,
    source VARCHAR(20) NOT NULL,
    CONSTRAINT pk_theme_translations PRIMARY KEY (theme_id, locale)
);

CREATE TABLE IF NOT EXISTS public.route_translations (
    route_id INTEGER NOT NULL REFERENCES public.routes (id) ON DELETE CASCADE,
    locale VARCHAR(5) NOT NULL,
    title VARCHAR(200) NOT NULL,
    subtitle VARCHAR(250),
    description TEXT NOT NULL,
    source VARCHAR(20) NOT NULL,
    CONSTRAINT pk_route_translations PRIMARY KEY (route_id, locale)
);

CREATE TABLE IF NOT EXISTS public.place_translations (
    place_id INTEGER NOT NULL REFERENCES public.places (id) ON DELETE CASCADE,
    locale VARCHAR(5) NOT NULL,
    name VARCHAR(200),
    name_source VARCHAR(20),
    description TEXT,
    description_source VARCHAR(20),
    CONSTRAINT pk_place_translations PRIMARY KEY (place_id, locale)
);

-- The same checks on every table: a supported locale, a known source and no blank texts. For cities and places
-- each text carries its own source, and a row must translate at least one of them.
DO $$
DECLARE
    t TEXT;
    text_columns TEXT[];
    c TEXT;
BEGIN
    FOREACH t IN ARRAY ARRAY['city_translations', 'place_translations']
    LOOP
        FOREACH c IN ARRAY ARRAY['name', 'description']
        LOOP
            IF NOT EXISTS (SELECT 1 FROM pg_constraint
                           WHERE conname = 'chk_' || t || '_' || c || '_source' AND conrelid = ('public.' || t)::regclass) THEN
                EXECUTE format('ALTER TABLE public.%I ADD CONSTRAINT %I CHECK ((%I IS NULL AND %I IS NULL) OR (%I IS NOT NULL AND %I IS NOT NULL AND %I IN (''wikidata'', ''ai-assisted'', ''curated'')))',
                               t, 'chk_' || t || '_' || c || '_source', c, c || '_source', c, c || '_source', c || '_source');
            END IF;
        END LOOP;

        IF NOT EXISTS (SELECT 1 FROM pg_constraint
                       WHERE conname = 'chk_' || t || '_not_empty' AND conrelid = ('public.' || t)::regclass) THEN
            EXECUTE format('ALTER TABLE public.%I ADD CONSTRAINT %I CHECK (name IS NOT NULL OR description IS NOT NULL)',
                           t, 'chk_' || t || '_not_empty');
        END IF;
    END LOOP;

    FOREACH t IN ARRAY ARRAY['city_translations', 'theme_translations', 'route_translations', 'place_translations']
    LOOP
        IF NOT EXISTS (SELECT 1 FROM pg_constraint
                       WHERE conname = 'chk_' || t || '_locale' AND conrelid = ('public.' || t)::regclass) THEN
            EXECUTE format('ALTER TABLE public.%I ADD CONSTRAINT %I CHECK (locale IN (''en'', ''lt'', ''pl'', ''de'', ''it'', ''fr'', ''es''))',
                           t, 'chk_' || t || '_locale');
        END IF;

        IF t IN ('theme_translations', 'route_translations') AND NOT EXISTS (SELECT 1 FROM pg_constraint
                       WHERE conname = 'chk_' || t || '_source' AND conrelid = ('public.' || t)::regclass) THEN
            EXECUTE format('ALTER TABLE public.%I ADD CONSTRAINT %I CHECK (source IN (''wikidata'', ''ai-assisted'', ''curated''))',
                           t, 'chk_' || t || '_source');
        END IF;

        text_columns := CASE t
            WHEN 'route_translations' THEN ARRAY['title', 'subtitle', 'description']
            ELSE ARRAY['name', 'description']
        END;
        FOREACH c IN ARRAY text_columns
        LOOP
            IF NOT EXISTS (SELECT 1 FROM pg_constraint
                           WHERE conname = 'chk_' || t || '_' || c AND conrelid = ('public.' || t)::regclass) THEN
                EXECUTE format('ALTER TABLE public.%I ADD CONSTRAINT %I CHECK (%I IS NULL OR length(btrim(%I)) > 0)',
                               t, 'chk_' || t || '_' || c, c, c);
            END IF;
        END LOOP;
    END LOOP;
END;
$$;

GRANT SELECT ON TABLE
    public.city_translations,
    public.theme_translations,
    public.route_translations,
    public.place_translations
TO themetrail_app;

GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE
    public.city_translations,
    public.theme_translations,
    public.route_translations,
    public.place_translations
TO themetrail_importer;

COMMIT;
