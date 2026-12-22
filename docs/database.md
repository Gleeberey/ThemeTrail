# ThemeTrail — Database Documentation

## 1. Overview

ThemeTrail is a web application for discovering thematic walking routes in different cities. Its relational database stores cities, themes, routes, places of interest, and the recommended visiting order of places within each route.

The database is an operational (OLTP) catalog, not an analytical warehouse. The initial dataset contained three routes in Vilnius. Stage 6 (migration 001 and the data importer, see [data-pipeline.md](data-pipeline.md)) grew the catalog to ten cities and 30 routes with verified, attributed data. The model supports additional cities and routes without changing its core relationships.

**Implementation status (December 4, 2026):** the local PostgreSQL database, integrity rules, views, administrative procedure, access permissions and SQL tests have been implemented and verified. The frontend still uses a mock API; integration with the real backend and public deployment are pending.

## 2. Technology Choices

| Technology                          | Purpose                                                   |
| ----------------------------------- | --------------------------------------------------------- |
| PostgreSQL 17 (local version 17.12) | Relational DBMS                                           |
| SQL                                 | Schema definition, data manipulation and queries          |
| PL/pgSQL                            | Integrity functions, triggers, stored procedure and tests |
| pgAdmin 4                           | Administration and local verification                     |
| Git and GitHub                      | Version control of database scripts                       |
| ASP.NET Core, EF Core and Npgsql    | Planned backend integration                               |

PostgreSQL was selected for its relational model, ACID transactions, constraints, indexing, procedural SQL, views and role-based permissions. It suits the application's structured catalog and integrates with the planned .NET backend.

A separate analytical DBMS, data warehouse, or raw/staging/data mart architecture is not justified for the current operational workload. The prototype does not store user accounts or personal user profiles; personal-data masking is therefore not currently implemented. This decision must be reviewed if personal data is introduced, including any personal information in future attribution metadata.

## 3. Logical Architecture

The database consists of five related tables in the `public` schema. The planned application architecture is:

```mermaid
flowchart TD
    A[React Frontend] --> B[ASP.NET Core Web API]
    B --> C[Entity Framework Core / Npgsql]
    C --> D[PostgreSQL]
```

The future backend will read catalog data using a restricted database role. Administrative data maintenance is separate from application access. The diagram describes the target architecture, not a deployed end-to-end system.

## 4. Entity Relationship Diagram

```mermaid
erDiagram
    CITIES ||--o{ ROUTES : contains
    CITIES ||--o{ PLACES : contains
    THEMES ||--o{ ROUTES : categorizes
    ROUTES ||--o{ ROUTE_PLACES : includes
    PLACES ||--o{ ROUTE_PLACES : participates_in

    CITIES {
        integer id PK
        varchar name
        varchar country_code
    }
    THEMES {
        integer id PK
        varchar slug UK
        varchar name
        text description
        varchar icon
    }
    ROUTES {
        integer id PK
        integer city_id FK
        integer theme_id FK
        varchar slug
        varchar title
        varchar subtitle
        text description
        text image_url
        integer duration_minutes
    }
    PLACES {
        integer id PK
        integer city_id FK
        varchar name
        text description
        varchar address
        numeric latitude
        numeric longitude
        text image_url
        varchar image_alt
        text source_url
    }
    ROUTE_PLACES {
        integer route_id PK, FK
        integer place_id PK, FK
        integer visit_order
    }
```

| Relationship  | Cardinality                          |
| ------------- | ------------------------------------ |
| City — Route  | One-to-many                          |
| City — Place  | One-to-many                          |
| Theme — Route | One-to-many                          |
| Route — Place | Many-to-many, through `route_places` |

The junction table allows the same place to appear in different routes without duplicating its description, address or coordinates. Visiting order is specific to each route. The diagram shows the physical relationships; an additional trigger enforces same-city membership. The schema allows routes with no places, although the administrative replacement procedure requires a non-empty list.

## 5. Physical Model and Data Dictionary

All four entity identifiers are `INTEGER GENERATED ALWAYS AS IDENTITY` primary keys. `route_places` uses a composite primary key. Nullable fields are explicitly identified below.

### 5.1. `cities`

| Column       | Type         | Constraints     | Meaning                     |
| ------------ | ------------ | --------------- | --------------------------- |
| id           | INTEGER      | PK, identity    | City identifier             |
| name         | VARCHAR(150) | NOT NULL        | City name                   |
| country_code | VARCHAR(2)   | NOT NULL, CHECK | Two uppercase Latin letters |

- `uq_city`: UNIQUE (`name`, `country_code`).
- `chk_country_code`: matches `^[A-Z]{2}$`. This checks format, not membership in the ISO country code list.

### 5.2. `themes`

| Column      | Type         | Constraints      | Meaning                    |
| ----------- | ------------ | ---------------- | -------------------------- |
| id          | INTEGER      | PK, identity     | Theme identifier           |
| slug        | VARCHAR(100) | NOT NULL, UNIQUE | Stable thematic identifier |
| name        | VARCHAR(150) | NOT NULL         | Display name               |
| description | TEXT         | Nullable         | Theme description          |
| icon        | VARCHAR(50)  | Nullable         | Interface icon identifier  |

### 5.3. `routes`

| Column           | Type         | Constraints     | Meaning                        |
| ---------------- | ------------ | --------------- | ------------------------------ |
| id               | INTEGER      | PK, identity    | Route identifier               |
| city_id          | INTEGER      | FK, NOT NULL    | City containing the route      |
| theme_id         | INTEGER      | FK, NOT NULL    | Route theme                    |
| slug             | VARCHAR(100) | NOT NULL        | Route identifier within a city |
| title            | VARCHAR(200) | NOT NULL        | Route title                    |
| subtitle         | VARCHAR(250) | Nullable        | Short introduction             |
| description      | TEXT         | NOT NULL        | Route description              |
| image_url        | TEXT         | Nullable        | Route cover image reference    |
| duration_minutes | INTEGER      | Nullable, CHECK | Estimated duration in minutes  |
| distance_meters  | INTEGER      | Nullable, CHECK | Estimated walking distance (migration 001) |
| image_author     | TEXT         | Nullable        | Cover image author (migration 001) |
| image_license    | VARCHAR(100) | Nullable        | Cover image license short name (migration 001) |
| image_license_url | TEXT        | Nullable        | Link to the license text (migration 001) |
| image_source_url | TEXT         | Nullable        | Commons page of the cover image (migration 001) |

- `fk_route_city`: references `cities(id)`, ON DELETE RESTRICT.
- `fk_route_theme`: references `themes(id)`, ON DELETE RESTRICT.
- `uq_route_slug`: UNIQUE (`city_id`, `slug`).
- `chk_route_duration`: duration must be greater than zero when provided.
- `chk_route_distance` (migration 001): distance must be greater than zero when provided.
- `chk_route_image_attribution` (migration 001): a licensed image must have an image URL and a source page.

### 5.4. `places`

| Column      | Type         | Constraints     | Meaning                                |
| ----------- | ------------ | --------------- | -------------------------------------- |
| id          | INTEGER      | PK, identity    | Place identifier                       |
| city_id     | INTEGER      | FK, NOT NULL    | City containing the place              |
| name        | VARCHAR(200) | NOT NULL        | Place name                             |
| description | TEXT         | NOT NULL        | Place description                      |
| address     | VARCHAR(250) | NOT NULL        | Street address or location description |
| latitude    | NUMERIC(9,6) | Nullable, CHECK | Latitude in decimal degrees            |
| longitude   | NUMERIC(9,6) | Nullable, CHECK | Longitude in decimal degrees           |
| image_url   | TEXT         | Nullable        | Image reference                        |
| image_alt   | VARCHAR(250) | Nullable        | Alternative image text                 |
| source_url  | TEXT         | Nullable        | Reference source (Wikipedia article or Wikidata page) |
| wikidata_id | VARCHAR(20)  | Nullable, UNIQUE, CHECK | Wikidata QID, identity used by the importer (migration 001) |
| image_author | TEXT        | Nullable        | Image author as stated on Commons (migration 001) |
| image_license | VARCHAR(100) | Nullable      | License short name, for example CC BY-SA 4.0 (migration 001) |
| image_license_url | TEXT   | Nullable        | Link to the license text (migration 001) |
| image_source_url | TEXT    | Nullable        | Commons description page of the image (migration 001) |
| data_checked_at | TIMESTAMPTZ | Nullable, CHECK | When the importer fetched the place's data from Wikidata and Commons (the catalog's `fetchedAtUtc`); NULL when unknown (migration 007) |

- `fk_place_city`: references `cities(id)`, ON DELETE RESTRICT.
- `uq_place`: UNIQUE (`city_id`, `name`, `address`).
- `chk_latitude`: latitude between -90 and 90.
- `chk_longitude`: longitude between -180 and 180.
- `chk_coordinates_pair`: both coordinates must be present or both NULL.
- `chk_place_wikidata_id` (migration 001): QID has the form `Q` followed by digits; `uq_place_wikidata_id`: UNIQUE (`wikidata_id`), several NULLs are allowed for legacy rows.
- `chk_place_image_attribution` (migration 001): a licensed image must have an image URL and a source page.
- `chk_place_data_checked_at` (migration 007): the date, when present, is not earlier than 2000-01-01.

### 5.5. `route_places`

| Column      | Type    | Constraints      | Meaning                   |
| ----------- | ------- | ---------------- | ------------------------- |
| route_id    | INTEGER | PK, FK, NOT NULL | Related route             |
| place_id    | INTEGER | PK, FK, NOT NULL | Related place             |
| visit_order | INTEGER | NOT NULL, CHECK  | Position within the route |

- `pk_route_places`: PRIMARY KEY (`route_id`, `place_id`).
- `fk_route_place_route`: references `routes(id)`, ON DELETE CASCADE.
- `fk_route_place_place`: references `places(id)`, ON DELETE RESTRICT.
- `uq_route_visit_order`: UNIQUE (`route_id`, `visit_order`).
- `chk_visit_order`: visiting order must be positive.

The database prevents duplicate places and duplicate visiting positions within one route. Continuous numbering is assigned by the replacement procedure but is not enforced for arbitrary direct table changes.

## 6. Normalization

The model is designed according to Third Normal Form (3NF) for the intended catalog dependencies.

- **1NF:** fields contain individual values and repeating route members are represented as separate rows.
- **2NF:** visiting order depends on the full route-place relationship, not on either entity alone.
- **3NF:** city attributes, theme attributes and place descriptions are stored with their respective entities rather than repeated in routes or junction rows.

This reduces redundancy and insertion, update and deletion anomalies. The intentional use of views provides convenient read models without duplicating stored catalog records.

## 7. Data Integrity and Data Quality

### 7.1. Structural integrity

Primary keys uniquely identify records. Foreign keys reject invalid references. UNIQUE constraints prevent duplicate business keys and route membership. CHECK constraints validate country-code format, positive route duration, geographic ranges, coordinate pairing and positive visit order.

Deleting a route cascades to its junction records only. Referenced cities, themes and places cannot be deleted while dependent records exist.

### 7.2. Business integrity

`integrity.sql` checks existing route-place relationships and installs the following functions and triggers:

| Function                      | Responsibility                                                                 |
| ----------------------------- | ------------------------------------------------------------------------------ |
| `validate_route_place_city()` | Rejects a route-place link when the route and place belong to different cities |
| `prevent_city_change()`       | Rejects changing the city of an existing route or place                        |

| Trigger                         | Table        | Event                                         |
| ------------------------------- | ------------ | --------------------------------------------- |
| `trg_validate_route_place_city` | route_places | BEFORE INSERT or UPDATE OF route_id, place_id |
| `trg_route_city_immutable`      | routes       | BEFORE UPDATE OF city_id                      |
| `trg_place_city_immutable`      | places       | BEFORE UPDATE OF city_id                      |

The triggers reject violations with SQLSTATE `23514`. City assignments are treated as immutable to preserve consistency. A correction that requires changing a city must be handled through a deliberate administrative data migration rather than a normal UPDATE.

### 7.3. Data quality expectations

| Data                       | Expected quality                                             | Enforcement / verification                                                                   |
| -------------------------- | ------------------------------------------------------------ | -------------------------------------------------------------------------------------------- |
| Cities and themes          | Meaningful names, correct country codes and stable slugs     | Required fields, uniqueness, country-code format; factual review still needed                |
| Route membership           | Valid references, same city, unique places and positions     | Foreign keys, UNIQUE, CHECK, triggers                                                        |
| Visiting order             | Positive, meaningful sequence for a walking route            | Constraints; contiguous numbering through procedure; itinerary review required               |
| Coordinates                | Valid pair and accurate real-world position                  | Range and pair checks; source verification still required                                    |
| Route duration             | Positive and realistic estimate when available               | CHECK; walking-time validation planned                                                       |
| Descriptions and addresses | Accurate, non-empty meaningful content                       | Required fields reject NULL, but factual accuracy and non-blank text require review          |
| Images                     | Correct subject, accessible reference and compatible license | Source and attribution review planned; URL presence does not establish accuracy or licensing |

Database constraints enforce structural rules, not the factual accuracy of tourism content. Missing optional data is represented by NULL rather than fabricated values. Dataset expansion will include source verification and quality checks.

## 8. Indexing Strategy

| Explicit index              | Column                | Purpose                                         |
| --------------------------- | --------------------- | ----------------------------------------------- |
| `idx_routes_theme_id`       | routes.theme_id       | Filtering and joining routes by theme           |
| `idx_route_places_place_id` | route_places.place_id | Reverse lookup and reference checks for a place |
| `idx_routes_city_id`        | routes.city_id        | Filtering routes by city (migration 001)        |
| `idx_places_city_id`        | places.city_id        | Filtering places by city (migration 001)        |

PostgreSQL creates supporting unique indexes for primary keys and UNIQUE constraints. The `(city_id, slug)` key supports city-specific route lookup. The `(route_id, visit_order)` key can support ordered retrieval of route members. The `(city_id, name, address)` key can support city-based place lookup.

Indexes were selected according to anticipated query patterns. No performance gain or production-scale benchmark has been established; execution plans and performance will be evaluated with a larger dataset.

## 9. Database Views

`views.sql` creates two ordinary views:

| View                     | Purpose                                                                                                               |
| ------------------------ | --------------------------------------------------------------------------------------------------------------------- |
| `public.v_route_catalog` | Combines route, city and theme metadata with the number of places; includes routes with zero places using a LEFT JOIN |
| `public.v_route_details` | Combines route membership and visiting order with place descriptions, addresses, coordinates and image references     |

Example queries:

```sql
SELECT * FROM public.v_route_catalog ORDER BY route_id;
SELECT * FROM public.v_route_details ORDER BY route_id, visit_order;
```

Views simplify reusable catalog queries and do not physically store duplicate query results. Explicit ordering is required when displaying ordered route details. Migration 001 appends the new columns to both views (`wikidata_id` and the image attribution columns to `v_route_details`; `distance_meters` and the image attribution columns to `v_route_catalog`) without changing existing columns. Both views use `security_invoker = true`, so the calling role must have access to their underlying tables. The script grants SELECT on both views to `themetrail_app`.

Ordinary views are sufficient for the present catalog. Materialized views would introduce additional storage and refresh requirements without a demonstrated need. Backend use of these views is planned, not yet integrated.

## 10. Stored Procedure

`procedures.sql` creates `public.replace_route_places(INTEGER, INTEGER[])` for administrative route maintenance.

The procedure:

1. Checks that the route exists and locks its row using FOR UPDATE to serialize cooperating calls for the same route.
2. Rejects NULL, empty or multidimensional arrays, NULL place IDs and duplicate places.
3. Deletes the previous route-place links, not the place records.
4. Inserts the requested place IDs with sequential positions using `unnest(...) WITH ORDINALITY`.
5. Relies on foreign keys and integrity triggers to reject missing or cross-city places.

The procedure uses `SECURITY INVOKER`. EXECUTE is revoked from PUBLIC and `themetrail_app`. The application remains read-only. No administrative web interface is currently implemented.

An illustrative call for the initial dataset, executed by an administrator only when an actual change is intended:

```sql
CALL public.replace_route_places(1, ARRAY[1, 3, 4, 2]);
```

The identifiers are examples from the initial local dataset and must be checked before use elsewhere. The test script is the safer way to demonstrate the procedure because it rolls back all test row changes.

## 11. Transaction Management

Schema creation, seed data, integrity rules, access configuration, views and procedure installation use transactions with BEGIN and COMMIT. The procedure does not issue its own COMMIT: it participates in the caller's transaction, and failed calls roll back their changes within the relevant transaction or exception block.

The automated SQL test scripts use BEGIN and ROLLBACK. Expected exceptions are handled in PL/pgSQL subtransactions. Unexpected failures are reported as errors rather than successful test cases. Test rows and temporary route modifications are not persisted after a successful rollback. Identity sequence values may advance despite a rollback; identifiers do not need to be consecutive.

## 12. Access Control and Password Security

| Role             | Responsibility                                     |
| ---------------- | -------------------------------------------------- |
| `postgres`       | Local database administrator and maintenance       |
| `themetrail_app` | Restricted login for the planned read-only backend |
| `themetrail_importer` | Least-privilege role of the data importer (migration 002) |

The API role stays read-only. Catalog writes are performed only by the importer role or by an administrator.

| Permission (importer role `themetrail_importer`)           | Importer role |
| ---------------------------------------------------------- | ------------- |
| SELECT on the five catalog tables                          | Allowed       |
| INSERT, UPDATE on cities, routes, places, route_places     | Allowed       |
| INSERT, UPDATE on themes                                   | Denied (themes are managed by migrations) |
| DELETE, TRUNCATE on any table                              | Denied        |
| CREATE objects in public schema, superuser attributes      | Denied        |

The role is created without a password; the administrator sets it separately (`ALTER ROLE themetrail_importer PASSWORD '...'`) and the password is never committed. Migration 002 is covered by `database/migrations/002_importer_role_tests.sql`.

| Permission                                              | Application role                           |
| ------------------------------------------------------- | ------------------------------------------ |
| CONNECT to themetrail                                   | Allowed                                    |
| USAGE of public schema                                  | Allowed                                    |
| SELECT on five catalog tables and two views             | Allowed                                    |
| INSERT, UPDATE, DELETE on catalog tables                | Denied                                     |
| CREATE objects in public schema                         | Denied                                     |
| Execute administrative replacement procedure            | Restricted; attempted call denied in tests |
| Superuser, CREATEDB, CREATEROLE, REPLICATION, BYPASSRLS | Not granted                                |

Table grants were inspected and practical permission checks were executed using SET LOCAL ROLE. An independent pgAdmin connection also successfully authenticated as `themetrail_app` and read three routes, twelve places and both views.

The role is cluster-wide. This is a catalog-specific permissions model, not a claim that the role has no other PostgreSQL default privileges. New database objects require explicit permission review.

### Password storage

On December 4, 2026, `SHOW password_encryption` returned `scram-sha-256`. An administrator-only query classified the stored password verifiers in `pg_authid` for both `postgres` and `themetrail_app` as SCRAM-SHA-256 without displaying the verifiers themselves.

Passwords are configured outside committed SQL scripts. No passwords or real connection strings should be committed to Git. The backend should receive its credentials through local development secret management or an appropriate deployment secret store. Network authentication rules, TLS and production credential management remain to be verified during deployment.

## 13. Initial Dataset and Data Sources

| Table        | Initial record count (`seed.sql`) | After the Stage 6 import |
| ------------ | --------------------------------: | -----------------------: |
| cities       |                                 1 |                       10 |
| themes       |                                 3 |                        3 |
| routes       |                                 3 |                       30 |
| places       |                                12 |                      145 |
| route_places |                                12 |                      145 |

The Stage 6 counts were measured in a Testcontainers database (schema, seed, migrations, then `import` of `data/enriched/catalog.json`): 144 catalog places plus the legacy Vilnius Wedding Palace that has no Wikidata item. See [data-pipeline.md](data-pipeline.md) for sources, licenses and the pipeline.

The initial dataset was transferred from the frontend prototype and includes Historical Vilnius, 20th-century Architecture and Jewish Heritage, each with four places. `seed.sql` reproducibly loads reference and catalog data.

The current records are sufficient for the demonstrated local database scenarios, including temporary edge-case fixtures. The sufficiency of the dataset for the final academic assessment remains subject to expert review. Expansion to ten cities is the initial project target; further expansion is optional. No fixed city count is assumed to be a Database rubric requirement.

The prototype's Unsplash image references are replaced by Wikimedia Commons thumbnails with recorded author, license, license URL and source page for all 144 catalog places and all 30 routes; coordinates, Wikidata QIDs, source URLs, route distances and durations are populated by the importer. The legacy Wedding Palace keeps its original Unsplash reference. Descriptions and the hand-written addresses still require a human fact check. Images are referenced by URL rather than stored as binary files in PostgreSQL.

## 14. Demonstration Queries

| Query in `queries.sql`         | Verified result                 |
| ------------------------------ | ------------------------------- |
| Record counts                  | 31 records across five tables   |
| Route catalog and place counts | Three routes, four places each  |
| Ordered route places           | Twelve rows                     |
| Cross-city mismatch detection  | Zero rows                       |
| Installed integrity triggers   | Three triggers, four event rows |

These queries demonstrate joins, grouping, aggregation, ordering and database metadata inspection. Both additional views were also queried successfully under the application login, returning three catalog rows and twelve route-detail rows respectively.

## 15. Database Testing

Automated SQL test scripts were executed manually in pgAdmin 4 against local PostgreSQL 17.12 on December 4, 2026. Each script checks its expected conditions and reports failures or PASS notices. These tests are not currently integrated into CI.

| Suite                  | Verified cases                                                                                                                                                         |    Passed |
| ---------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------: |
| `integrity_tests.sql`  | Cross-city INSERT and UPDATE; route and place city changes; duplicate position; zero position; duplicate membership; valid link                                        |       8/8 |
| `constraint_tests.sql` | Missing route and place; invalid latitude and longitude; missing coordinate in either direction; valid coordinate pair                                                 |       7/7 |
| `access_tests.sql`     | Read allowed; INSERT, UPDATE and DELETE denied; CREATE privilege in public denied                                                                                      |       5/5 |
| `views_tests.sql`      | Catalog count; place counts; membership and positions; read-only view permissions                                                                                      |       4/4 |
| `procedure_tests.sql`  | Valid replacement; empty array; NULL array; NULL ID; duplicate ID; missing route; missing place; cross-city place; preservation after failure; application call denied |     10/10 |
| **Total**              | **34 implemented SQL test cases**                                                                                                                                      | **34/34** |

All five suites reported successful completion with ROLLBACK. The original 31-record count was verified again after the integrity tests. The procedure tests checked preservation of the intermediate valid route after failed replacement calls and then rolled back the enclosing transaction.

The five demonstration queries, manual view queries, independent connection and password-verifier checks are additional verification activities, not included in the 34 automated SQL cases. A 100% pass rate refers only to the implemented cases, not exhaustive coverage, performance, concurrency stress testing, or production readiness.

## 16. Repository Structure

```text
ThemeTrail/
├── database/
│   ├── access_control.sql
│   ├── access_tests.sql
│   ├── constraint_tests.sql
│   ├── integrity.sql
│   ├── integrity_tests.sql
│   ├── migrations/
│   │   ├── 001_multi_city_enrichment.sql
│   │   ├── 001_multi_city_enrichment_tests.sql
│   │   ├── 002_importer_role.sql
│   │   └── 002_importer_role_tests.sql
│   ├── procedures.sql
│   ├── procedure_tests.sql
│   ├── queries.sql
│   ├── schema.sql
│   ├── seed.sql
│   ├── views.sql
│   └── views_tests.sql
└── docs/
    ├── database.md
    └── frontend.md
```

| Script               | Responsibility                                      |
| -------------------- | --------------------------------------------------- |
| `schema.sql`         | Tables, keys, constraints and indexes               |
| `seed.sql`           | Initial reference and catalog data                  |
| `integrity.sql`      | Integrity functions and triggers                    |
| `access_control.sql` | Application login and base-table permissions        |
| `views.sql`          | Catalog views and corresponding grants              |
| `procedures.sql`     | Administrative procedure and execution restrictions |
| `migrations/*.sql`   | Ordered, idempotent schema migrations after the base scripts (001 enrichment, 002 importer role) and their tests |
| `queries.sql`        | Demonstration and verification queries              |
| `*_tests.sql`        | Reproducible SQL test suites                        |

## 17. Database Setup and Reproduction

Prerequisites: PostgreSQL 17, pgAdmin 4 or another SQL client, administrator access and a copy of the ThemeTrail repository.

1. Create an empty database named `themetrail` as an administrator.
2. Open a SQL session connected to that database.
3. Execute `database/schema.sql`.
4. Execute `database/seed.sql`.
5. Execute `database/integrity.sql`.
6. Execute `database/access_control.sql` on a fresh PostgreSQL cluster where `themetrail_app` does not already exist. If the role exists, inspect its attributes and reapply the relevant database/schema/table grants to the new database separately; do not blindly rerun CREATE ROLE.
7. Set the application role password separately using pgAdmin or another secure administrative method. Verify SCRAM-SHA-256 password storage.
8. Execute `database/views.sql`.
9. Execute `database/procedures.sql`.
10. Execute `database/queries.sql`, inspecting each result separately.
11. Run all five test scripts as an administrator in the development database: `integrity_tests.sql`, `constraint_tests.sql`, `access_tests.sql`, `views_tests.sql`, `procedure_tests.sql`.
12. Verify independent application-role login and SELECT access to the catalog views.

The schema and seed scripts are intended for initial installation on an empty database, not for repeated execution against populated databases. The test suites depend on the initial dataset and installed objects. Use an isolated development or test database, not a production catalog. If a test fails and leaves the transaction aborted, issue ROLLBACK before continuing.

| Local connection parameter | Value                                              |
| -------------------------- | -------------------------------------------------- |
| Host                       | localhost                                          |
| Port                       | 5432                                               |
| Database                   | themetrail                                         |
| Application username       | themetrail_app                                     |
| Password                   | Configured locally; not included in the repository |

The password verification step uses `SHOW password_encryption;` and, as administrator, a classification query that returns the storage format rather than raw verifiers:

```sql
SELECT rolname AS role_name,
       CASE
           WHEN rolpassword IS NULL THEN 'No password'
           WHEN rolpassword LIKE 'SCRAM-SHA-256$%' THEN 'SCRAM-SHA-256'
           WHEN rolpassword LIKE 'md5%' THEN 'MD5'
           ELSE 'Other'
       END AS password_storage
FROM pg_authid
WHERE rolname IN ('postgres', 'themetrail_app')
ORDER BY rolname;
```

## 18. Database Versioning

SQL definitions, seed data, permission scripts and tests are maintained in the Git repository. The initial schema and seed commit is `39a2bc3`. The current development workflow is `feature/database` → `develop` → `main`, with reviewed pull requests before integration. Git commit history records changes to the scripts; Git does not automatically synchronize or migrate independently running databases.

Schema evolution uses ordered, version-controlled SQL migrations in `database/migrations/` (`001_multi_city_enrichment.sql`, `002_importer_role.sql`), applied after the base scripts and written to be idempotent (`IF NOT EXISTS`, guarded constraints, `CREATE OR REPLACE VIEW`). Each migration has a SQL test script; the integration tests apply them twice. Applied-version tracking is not implemented: the order is documented and the scripts can be re-run safely. The EF model is re-scaffolded after each migration (against a disposable database only). Existing data must be preserved through tested migrations rather than repeatedly running the initial schema or seed scripts. New objects must also receive a permission review and regression tests.

## 19. Academic Requirements Alignment

The applicable rubric is [Database — Transactional Databases (OLTP)](https://fictional-parakeet-5v5zgoe.pages.github.io/04-technical-requirements/04b-data-layer/database/).

The implementation addresses relational design, data dictionary, logical and physical schemas, 3NF design, SQL-based creation, constraints, transactions, reference-data loading, role separation, secure password verifiers, justified indexes, business-logic functions and triggers, a stored procedure, views and Git-based version history.

Multiple DBMSs and warehouse layers are not justified for the current scope. User-data anonymization is not currently applicable to the catalog's intended user data model. Dataset adequacy, future non-superuser backend use, deployment and overall academic compliance still require further work or expert confirmation. No particular grade is claimed.

## 20. Current Limitations and Next Steps

- Publish and review the current database changes; verify Mermaid rendering on GitHub.
- Integrate ASP.NET Core, EF Core and Npgsql using `themetrail_app`.
- Establish a database migration baseline and agree on the real API contract.
- Expand the catalog with verified cities, places, addresses, coordinates, route durations and appropriately licensed images.
- Implement map integration, end-to-end tests, deployment and performance evaluation.

The initial database provides a tested relational foundation for backend integration. Full application functionality, expanded data quality, production security and expert approval are not yet established.
