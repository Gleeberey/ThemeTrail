# ThemeTrail — Data Pipeline (Stage 6)

This document describes how the catalog grows from one city to ten European cities with real, attributed data, and how
to repeat or extend that process. The pipeline is automated and repeatable: curated route definitions go in, a
validated enriched catalog comes out, and an idempotent importer loads it into PostgreSQL.

```text
data/curation/routes.json ──fetch──▶ data/enriched/catalog.json ──validate──▶ import ──▶ PostgreSQL
 (curated, Russian texts,            (Wikidata + Commons facts,    (rules below)   (themetrail_importer
  QIDs, order)                        attribution, timestamp)                        role, one transaction)
```

## 1. Result

| Item                     | Count |
| ------------------------ | ----: |
| Cities                   |    10 |
| Routes (3 per city)      |    30 |
| Places in the catalog    |   144 |
| Places with free images  |   144 |
| Route-place associations |   144 |

Cities: Vilnius, Warsaw, Kraków, Prague, Berlin, Vienna, Budapest, Riga, Rome, Paris. Each city has one route per
existing theme (`history`, `architecture`, `heritage`); a route has 3 to 6 places in a walkable order. The route slug
equals the theme slug, so the three legacy Vilnius routes (ids 1 to 3) are adopted rather than duplicated.

The real database additionally keeps one legacy Vilnius place (the Wedding Palace, see section 8).

## 2. Sources and licenses

| Data                                        | Source                                               | License / terms                            | Where it is stored                                       |
| ------------------------------------------- | ---------------------------------------------------- | ------------------------------------------ | -------------------------------------------------------- |
| Place identity (QID), coordinates (P625)    | Wikidata                                             | CC0                                        | `places.wikidata_id`, `latitude`, `longitude`            |
| Names (ru label, ruwiki title, en label)    | Wikidata                                             | CC0                                        | `places.name`                                            |
| Address (P6375, P669 + P670) or curated     | Wikidata; otherwise written by hand (see section 7)  | CC0 / own work                             | `places.address`                                         |
| Image file name (P18)                       | Wikidata                                             | CC0                                        | `places.image_url` (thumbnail)                           |
| Image author, license, license URL, page    | Wikimedia Commons API (`imageinfo`, `extmetadata`)   | Per file: CC BY, CC BY-SA, CC0, PD         | `places.image_author`, `image_license`, `image_license_url`, `image_source_url` |
| Article link                                | Wikipedia (ruwiki, else enwiki, else Wikidata page)  | Link only, no text copied                  | `places.source_url`                                      |
| Route and place descriptions (Russian)      | Written for ThemeTrail from facts                    | Project content, not copied from Wikipedia | `routes.description`, `places.description`               |
| Walking distance and duration of routes     | Computed by the importer from the coordinates        | Derived estimate                           | `routes.distance_meters`, `duration_minutes`             |

Only free licenses are accepted: CC BY, CC BY-SA (any version or port), CC0 and public domain. Images under CC BY-NC,
CC BY-ND, GFDL-only, the Free Art License (`FAL`) and anything unknown are rejected by the validator. Of the 144
images in the catalog, 112 are CC BY-SA, 24 are CC BY, 6 are public domain and 2 are CC0.

Wikimedia Commons serves thumbnails only at fixed widths, so the "800 px" request returns a thumbnail of about 960 px.
The stored `image_url` is that thumbnail, not the original file.

### Attribution display requirement

CC BY and CC BY-SA require attribution. Every client that displays a place or route image must show, next to the
image, the author, the license (linked to `licenseUrl`) and a link to the Commons page (`sourceUrl`). The API returns
this as `imageAttribution` on places, nested route places and routes:

```json
"imageAttribution": {
  "author": "BigHead",
  "license": "CC BY-SA 4.0",
  "licenseUrl": "https://creativecommons.org/licenses/by-sa/4.0",
  "sourceUrl": "https://commons.wikimedia.org/wiki/File:Gedimino_pilis_by_Augustas_Didzgalvis.jpg"
}
```

`imageAttribution` is `null` for images without a recorded license (the legacy Unsplash photo of the Wedding Palace).
The frontend does not render attribution yet; this is the next frontend task. A route image is the image of its first
stop and carries the same attribution.

The Wikimedia User-Agent policy is followed: the importer identifies itself as
`ThemeTrail-DataImporter/1.0 (https://github.com/Gleeberey/ThemeTrail)` (no personal data), requests are sequential,
Wikidata calls use batches of at most 50 ids, and HTTP 429 and 5xx responses are retried with exponential backoff that
honours `Retry-After`.

## 3. Files

| File                                                  | Role                                                                      |
| ----------------------------------------------------- | ------------------------------------------------------------------------- |
| `data/curation/routes.json`                           | Curated input: cities, routes, ordered QIDs, Russian titles and texts     |
| `data/curation/research-notes.md`                     | Research log of verified QIDs and decisions                               |
| `data/enriched/catalog.json`                          | Fetched output, committed; every place and image has full attribution     |
| `backend/tools/ThemeTrail.DataImporter`               | .NET 10 console tool: `fetch`, `validate`, `import`                       |
| `backend/tests/ThemeTrail.DataImporter.Tests`         | Unit tests and Testcontainers integration tests                           |
| `database/migrations/001_multi_city_enrichment.sql`   | New columns, constraints, neutral theme names, extended views             |
| `database/migrations/002_importer_role.sql`           | Least-privilege `themetrail_importer` role                                |
| `database/migrations/*_tests.sql`                     | SQL tests of both migrations                                              |

`routes.json` schema (per place): `wikidataId` (required), `description` (required, Russian), optional `name`
(curated Russian name, used when the Wikidata label is missing or poor), `address`, `imageFile` (Commons file used
instead of P18, for example when the only P18 file has a non-free license) and `legacy` (`name` + `address` of a
pre-existing database row that this place adopts). Route titles must contain the Russian city name.

## 4. Commands

Run from the repository root. Build once with `dotnet build backend/tools/ThemeTrail.DataImporter -c Release`; the
examples call the built assembly directly.

```powershell
$importer = 'backend/tools/ThemeTrail.DataImporter/bin/Release/net10.0/ThemeTrail.DataImporter.dll'

# 1. Query Wikidata and Commons, write data/enriched/catalog.json (needs internet access)
dotnet $importer fetch

# 2. Check the result; exit code 1 on any error
dotnet $importer validate

# 3. Load into PostgreSQL (see section 9 before using it on a real database)
$env:THEMETRAIL_IMPORT_CONNECTION = '<connection string of themetrail_importer>'
dotnet $importer import --dry-run     # runs everything, then rolls back
dotnet $importer import
```

Options: `fetch --routes <file> --output <file>`, `validate --catalog <file> --routes <file>`,
`import --catalog <file> --dry-run --allow-any-role`. The connection string is read from the
`THEMETRAIL_IMPORT_CONNECTION` environment variable and is never accepted on the command line or printed.
`import` refuses to run with any other role unless `--allow-any-role` is given (for throwaway databases).

What `fetch` does: reads `routes.json`; fetches the Wikidata items of all places and cities (`wbgetentities`, 50 ids
per request, labels `ru|en`, sitelinks `ruwiki|enwiki`); fetches labels of referenced streets and districts; requests
`imageinfo` with `extmetadata` from Commons for every image candidate (all non-deprecated P18 values, or the curated
`imageFile`); picks the first candidate with a free license; resolves the name (curated, ru label, ruwiki title, en
label), address (curated, P6375, P669 + P670, P131, city) and source URL; computes route distance and duration; writes
`catalog.json` with the fetch timestamp.

Route estimates: distance is the sum of straight legs between consecutive stops multiplied by 1.3 (street detour
factor), rounded to 10 m; duration is distance at 80 m/min plus 10 minutes per stop, rounded to 5 minutes. They are
estimates, not routed walking times.

## 5. Validation rules

`validate` (and `import`, before touching the database) rejects a catalog when any of these fails:

- Catalog has cities and a fetch timestamp; country code is two uppercase letters; city and route QIDs are well formed.
- Every route has at least 3 places, a known theme, a unique slug within its city, a title containing the Russian city
  name, a description, and a computed distance and duration.
- No duplicate Wikidata QID anywhere in the catalog; no duplicate (city, name, address), which would violate `uq_place`.
- Every place has coordinates in range, not (0, 0), and within 20 km of its city centre (catches a wrong QID).
- Every place and route has a free-licensed image with an https URL, a Commons source page, an author (not required for
  public domain and CC0) and a license URL for CC licenses.
- Consecutive stops are at most 3 km apart (straight line); legs above 2 km are reported as warnings.
- `validate` also checks that the catalog matches `routes.json` (same cities, routes, places and order).

The committed `catalog.json` is validated by a unit test on every test run, so an inconsistent catalog cannot be merged
unnoticed.

Result of the real run on December 7, 2026: `Validated 10 cities, 30 routes, 144 places: 0 errors, 0 warnings`.

## 6. Idempotency and safety of `import`

- Everything runs in one transaction; any error rolls the whole import back.
- Places are matched by Wikidata QID. A pre-existing row without a QID is adopted only through an explicit `legacy`
  pointer (exact name and address in the same city); the row keeps its id.
- Routes are matched by (city, slug). Cities by (name, country code).
- A row is updated only if a value differs, so a second run reports `0` changes (tested).
- `route_places` is reordered in two phases because `UNIQUE (route_id, visit_order)` forbids swapping in place:
  existing rows are shifted by +10000, missing links are inserted at +20000, then every row gets its final order.
- The importer never deletes (the role has no DELETE privilege). Legacy places that cannot be matched are reported and
  left untouched; links that are no longer in the catalog stay after the managed places and are reported.
- A place whose QID already exists in another city, or a missing theme, aborts the import.

## 7. Exceptions and limitations

- **Free-license replacements.** Five places had only a Free Art License (`FAL`) image on Wikidata (Charles Bridge, Old
  Town Square and National Theatre in Prague; Berliner Philharmonie and Neue Nationalgalerie in Berlin). They keep their
  places, but `routes.json` points them to other free Commons files (`imageFile`).
- **Vilnius opera building** (Q12118147) has no P18; a CC BY 2.0 Commons file is set through `imageFile`.
- **Replaced places.** Wikidata item Q117604261 (ICE Kraków Congress Centre) has no coordinates; the Kraków architecture
  route uses MOCAK and the Corpus Christi Basilica instead. The Vilnius Wedding Palace has no Wikidata item and is not in
  the catalog.
- **Addresses.** 85 of 144 addresses were written by hand in `routes.json` (street name and number, or square) because
  Wikidata addresses were missing, approximate or badly formatted. They were not verified against a second source; spot
  check them before publishing. 44 come from Wikidata P6375 and 15 from P669 + P670.
- **Descriptions.** Russian texts were written from general knowledge of the facts and the Wikidata/Wikipedia items; they
  were not copied from Wikipedia, but a human reviewer should proof-read the facts before the thesis defence.
- **Estimates.** Route distance and duration are straight-line estimates.
- **Riga heritage** has only 3 places because no further coordinate-bearing Wikidata item with a free image was found
  (the Riga Ghetto item has only approximate coordinates and was excluded); all other routes have 4 to 6 places.

## 8. Legacy data of the existing database

The database created from `seed.sql` contains 12 Vilnius places. Eleven are adopted through `legacy` pointers (their
names, descriptions, coordinates and images are replaced by verified data; ids and route membership are preserved).
`Дворец бракосочетаний` (K. Kalinausko g. 21) has no Wikidata item and cannot be matched; the importer reports it and
leaves it untouched. It therefore stays as the last stop of the Vilnius architecture route with no coordinates and a
non-attributed Unsplash image. If the author decides to remove it, run as administrator after a backup:

```sql
DELETE FROM route_places WHERE place_id = (SELECT id FROM places WHERE name = 'Дворец бракосочетаний');
DELETE FROM places WHERE name = 'Дворец бракосочетаний' AND wikidata_id IS NULL;
```

## 9. Applying the pipeline to a real database

Do not run any of this against the `themetrail` database without the author's approval. Order of operations:

1. **Back up first** (custom format, restorable with `pg_restore`):

   ```powershell
   pg_dump -h localhost -p 5432 -U postgres -Fc -f themetrail-before-stage6.dump themetrail
   ```

   Test the restore into a scratch database (`createdb themetrail_restore_test`, `pg_restore -d themetrail_restore_test ...`).

2. Apply migrations as administrator, in order:

   ```powershell
   psql -h localhost -U postgres -d themetrail -v ON_ERROR_STOP=1 -f database/migrations/001_multi_city_enrichment.sql
   psql -h localhost -U postgres -d themetrail -v ON_ERROR_STOP=1 -f database/migrations/002_importer_role.sql
   psql -h localhost -U postgres -d themetrail -f database/migrations/001_multi_city_enrichment_tests.sql
   psql -h localhost -U postgres -d themetrail -f database/migrations/002_importer_role_tests.sql
   ```

   Both migrations are idempotent. Migration 001 renames the three themes to city-neutral names.

3. Set the importer password interactively (not in a committed file):
   `ALTER ROLE themetrail_importer PASSWORD '...';` then keep the connection string in the shell session only.
4. `dotnet $importer validate`, then `import --dry-run`, then `import`. Read the summary: it lists unmatched legacy places.
5. Re-run the SQL test suites (`integrity_tests.sql`, `constraint_tests.sql`, `access_tests.sql`, `views_tests.sql`,
   `procedure_tests.sql`). They all passed (8, 7, 5, 4 and 10 checks) in a Docker database after the same sequence
   (base scripts, migrations, CLI `import` as `themetrail_importer`, second `import` with `0` changes). The "31 records"
   statements in older documents describe the original seed only.
6. Restart the API; its read-only `themetrail_app` role needs no change.

Rollback: restore the dump into a fresh database. There is no "undo import" because the importer never deletes.

## 10. Tests

| Suite                                   | What it proves                                                                                                 |
| --------------------------------------- | -------------------------------------------------------------------------------------------------------------- |
| `database/migrations/*_tests.sql`       | New columns and constraints, unique QID, license rules, extended views, privileges of importer and API role     |
| `ThemeTrail.DataImporter.Tests` (unit)  | Wikidata/Commons parsing, license rules, name/address/image fallback, metrics, validator rules, retry/backoff   |
| `ThemeTrail.DataImporter.Tests` (DB)    | Schema + seed + migrations (twice) + role + import of the committed catalog in PostgreSQL 17; counts; second run changes nothing; two-phase reorder; dry run; atomic failure; API role cannot write; importer cannot delete |
| `ThemeTrail.Api.IntegrationTests`       | The API served from the imported multi-city database: new fields, cross-city filtering isolation               |

The fetch step needs internet access and is therefore not part of the automated test run; its parsing and mapping are
covered with recorded JSON in unit tests.

## 11. Adding a city or route

1. Add the city and its routes to `routes.json` (QIDs from Wikidata; check coordinates and that the item has a free
   P18 image or provide `imageFile`).
2. `fetch`, then `validate`. Fix every error: replace the place, set `imageFile`, `name` or `address`.
3. Update the expected counts in the integration tests, commit `routes.json` and `catalog.json`, and import as in section 9.
