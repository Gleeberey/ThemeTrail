
-- ThemeTrail: stored procedures.
-- Execute after integrity.sql and access_control.sql.

BEGIN;

CREATE OR REPLACE PROCEDURE public.replace_route_places(
    p_route_id INTEGER,
    p_place_ids INTEGER[]
)
LANGUAGE plpgsql
SECURITY INVOKER
AS $$
BEGIN

    -- Validate and lock the route.

    PERFORM id
    FROM public.routes
    WHERE id = p_route_id
    FOR UPDATE;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'Route does not exist'
            USING ERRCODE = '23503';
    END IF;


    -- Validate the input array.

    IF p_place_ids IS NULL
       OR cardinality(p_place_ids) = 0
       OR array_ndims(p_place_ids) IS DISTINCT FROM 1
    THEN
        RAISE EXCEPTION 'Route must contain a non-empty list of places'
            USING ERRCODE = '23514';
    END IF;


    -- Reject NULL place identifiers.

    IF array_position(p_place_ids, NULL) IS NOT NULL THEN
        RAISE EXCEPTION 'Place identifiers cannot be NULL'
            USING ERRCODE = '23514';
    END IF;


    -- Reject duplicate place identifiers.

    IF EXISTS (
        SELECT place_id
        FROM unnest(p_place_ids) AS p(place_id)
        GROUP BY place_id
        HAVING COUNT(*) > 1
    ) THEN
        RAISE EXCEPTION 'Duplicate places are not allowed'
            USING ERRCODE = '23505';
    END IF;


    -- Remove existing route-place relationships.

    DELETE FROM public.route_places
    WHERE route_id = p_route_id;


    -- Insert places with automatically assigned visit order.

    INSERT INTO public.route_places (
        route_id,
        place_id,
        visit_order
    )
    SELECT
        p_route_id,
        p.place_id,
        p.position::INTEGER
    FROM unnest(p_place_ids)
        WITH ORDINALITY AS p(place_id, position);

END;
$$;


-- Restrict procedure execution to authorized administrators.

REVOKE EXECUTE ON PROCEDURE
    public.replace_route_places(INTEGER, INTEGER[])
FROM PUBLIC;

REVOKE EXECUTE ON PROCEDURE
    public.replace_route_places(INTEGER, INTEGER[])
FROM themetrail_app;

COMMIT;
