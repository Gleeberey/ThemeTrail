-- ThemeTrail Database Schema
-- PostgreSQL 17
-- Diploma project

BEGIN;

-- 1. Cities

CREATE TABLE cities (
    id INTEGER GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name VARCHAR(150) NOT NULL,
    country_code VARCHAR(2) NOT NULL,

    CONSTRAINT uq_city
        UNIQUE (name, country_code),

    CONSTRAINT chk_country_code
        CHECK (country_code ~ '^[A-Z]{2}$')
);

-- 2. Themes

CREATE TABLE themes (
    id INTEGER GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    slug VARCHAR(100) NOT NULL UNIQUE,
    name VARCHAR(150) NOT NULL,
    description TEXT,
    icon VARCHAR(50)
);

-- 3. Routes

CREATE TABLE routes (
    id INTEGER GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    city_id INTEGER NOT NULL,
    theme_id INTEGER NOT NULL,
    slug VARCHAR(100) NOT NULL,
    title VARCHAR(200) NOT NULL,
    subtitle VARCHAR(250),
    description TEXT NOT NULL,
    image_url TEXT,
    duration_minutes INTEGER,

    CONSTRAINT fk_route_city
        FOREIGN KEY (city_id)
        REFERENCES cities(id)
        ON DELETE RESTRICT,

    CONSTRAINT fk_route_theme
        FOREIGN KEY (theme_id)
        REFERENCES themes(id)
        ON DELETE RESTRICT,

    CONSTRAINT uq_route_slug
        UNIQUE (city_id, slug),

    CONSTRAINT chk_route_duration
        CHECK (duration_minutes > 0)
);

-- 4. Places

CREATE TABLE places (
    id INTEGER GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    city_id INTEGER NOT NULL,
    name VARCHAR(200) NOT NULL,
    description TEXT NOT NULL,
    address VARCHAR(250) NOT NULL,
    latitude NUMERIC(9,6),
    longitude NUMERIC(9,6),
    image_url TEXT,
    image_alt VARCHAR(250),
    source_url TEXT,

    CONSTRAINT fk_place_city
        FOREIGN KEY (city_id)
        REFERENCES cities(id)
        ON DELETE RESTRICT,

    CONSTRAINT uq_place
        UNIQUE (city_id, name, address),

    CONSTRAINT chk_latitude
        CHECK (latitude BETWEEN -90 AND 90),

    CONSTRAINT chk_longitude
        CHECK (longitude BETWEEN -180 AND 180),

    CONSTRAINT chk_coordinates_pair
        CHECK (
            (latitude IS NULL AND longitude IS NULL)
            OR
            (latitude IS NOT NULL AND longitude IS NOT NULL)
        )
);

-- 5. Route places

CREATE TABLE route_places (
    route_id INTEGER NOT NULL,
    place_id INTEGER NOT NULL,
    visit_order INTEGER NOT NULL,

    CONSTRAINT pk_route_places
        PRIMARY KEY (route_id, place_id),

    CONSTRAINT fk_route_place_route
        FOREIGN KEY (route_id)
        REFERENCES routes(id)
        ON DELETE CASCADE,

    CONSTRAINT fk_route_place_place
        FOREIGN KEY (place_id)
        REFERENCES places(id)
        ON DELETE RESTRICT,

    CONSTRAINT uq_route_visit_order
        UNIQUE (route_id, visit_order),

    CONSTRAINT chk_visit_order
        CHECK (visit_order > 0)
);

-- Indexes

CREATE INDEX idx_routes_theme_id
    ON routes(theme_id);

CREATE INDEX idx_route_places_place_id
    ON route_places(place_id);

COMMIT;