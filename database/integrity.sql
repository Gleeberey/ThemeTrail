
BEGIN;

-- Validate existing route-place relationships.

DO $$
BEGIN
    IF EXISTS (
        SELECT 1
        FROM route_places rp
        JOIN routes r ON r.id = rp.route_id
        JOIN places p ON p.id = rp.place_id
        WHERE r.city_id IS DISTINCT FROM p.city_id
    ) THEN
        RAISE EXCEPTION
            'Existing route-place relationships contain city mismatches';
    END IF;
END;
$$;


-- Ensure that a route and its place belong to the same city.

CREATE OR REPLACE FUNCTION validate_route_place_city()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
    IF EXISTS (
        SELECT 1
        FROM routes r
        CROSS JOIN places p
        WHERE r.id = NEW.route_id
          AND p.id = NEW.place_id
          AND r.city_id IS DISTINCT FROM p.city_id
    ) THEN
        RAISE EXCEPTION
            'Route and place must belong to the same city'
            USING ERRCODE = '23514';
    END IF;

    RETURN NEW;
END;
$$;


DROP TRIGGER IF EXISTS trg_validate_route_place_city
ON route_places;

CREATE TRIGGER trg_validate_route_place_city
BEFORE INSERT OR UPDATE OF route_id, place_id
ON route_places
FOR EACH ROW
EXECUTE FUNCTION validate_route_place_city();


-- Prevent changing the city of an existing route or place.

CREATE OR REPLACE FUNCTION prevent_city_change()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
    IF NEW.city_id IS DISTINCT FROM OLD.city_id THEN
        RAISE EXCEPTION
            'Changing city_id in table % is not allowed',
            TG_TABLE_NAME
            USING ERRCODE = '23514';
    END IF;

    RETURN NEW;
END;
$$;


DROP TRIGGER IF EXISTS trg_route_city_immutable
ON routes;

CREATE TRIGGER trg_route_city_immutable
BEFORE UPDATE OF city_id
ON routes
FOR EACH ROW
EXECUTE FUNCTION prevent_city_change();


DROP TRIGGER IF EXISTS trg_place_city_immutable
ON places;

CREATE TRIGGER trg_place_city_immutable
BEFORE UPDATE OF city_id
ON places
FOR EACH ROW
EXECUTE FUNCTION prevent_city_change();

COMMIT;
