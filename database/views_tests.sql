-- ThemeTrail: automated database view tests.
-- Execute as a database administrator.

BEGIN;

SET LOCAL ROLE themetrail_app;

DO $$
BEGIN

    -- Test 1: Verify route catalog completeness.

    IF (SELECT COUNT(*) FROM public.v_route_catalog)
        <> (SELECT COUNT(*) FROM public.routes)
    THEN
        RAISE EXCEPTION 'FAIL: Test 1';
    END IF;

    RAISE NOTICE 'PASS: Test 1 - Route catalog count is correct';


    -- Test 2: Verify place counts for each route.

    IF EXISTS (
        SELECT 1
        FROM public.v_route_catalog v
        WHERE v.place_count IS DISTINCT FROM (
            SELECT COUNT(*)
            FROM public.route_places rp
            WHERE rp.route_id = v.route_id
        )
    ) THEN
        RAISE EXCEPTION 'FAIL: Test 2';
    END IF;

    RAISE NOTICE 'PASS: Test 2 - Route place counts are correct';


    -- Test 3: Verify route-place relationships and visit order.

    IF EXISTS (
        SELECT route_id, place_id, visit_order
        FROM public.route_places

        EXCEPT ALL

        SELECT route_id, place_id, visit_order
        FROM public.v_route_details
    ) OR EXISTS (
        SELECT route_id, place_id, visit_order
        FROM public.v_route_details

        EXCEPT ALL

        SELECT route_id, place_id, visit_order
        FROM public.route_places
    ) THEN
        RAISE EXCEPTION 'FAIL: Test 3';
    END IF;

    RAISE NOTICE 'PASS: Test 3 - Route details are correct';


    -- Test 4: Verify read-only view permissions.

    IF NOT has_table_privilege(
        current_user, 'public.v_route_catalog', 'SELECT'
    ) OR NOT has_table_privilege(
        current_user, 'public.v_route_details', 'SELECT'
    ) OR has_table_privilege(
        current_user, 'public.v_route_catalog',
        'INSERT, UPDATE, DELETE'
    ) OR has_table_privilege(
        current_user, 'public.v_route_details',
        'INSERT, UPDATE, DELETE'
    ) THEN
        RAISE EXCEPTION 'FAIL: Test 4';
    END IF;

    RAISE NOTICE 'PASS: Test 4 - View permissions are correct';

    RAISE NOTICE 'All 4 view tests passed successfully';

END;
$$;

ROLLBACK;