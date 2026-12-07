# Data Expansion — Research Notes (work in progress)

Status as of December 7, 2026: **Stage 6 implemented on `feature/data-expansion`.** The candidates below were turned
into `data/curation/routes.json` (10 cities, 30 routes, 144 places) and validated against Wikidata and Commons by
`ThemeTrail.DataImporter` (`data/enriched/catalog.json`, 0 errors). See `docs/data-pipeline.md`. The remaining
deliverables list at the end is kept for history; the sections below record the research that led to the dataset.

## Verified candidate QIDs

### Vilnius (Q216)
Cathedral Q1281237 · Gediminas' Tower Q1497616 · Vilnius University Q658192 · St. Anne's Church Q937290 ·
Choral Synagogue Q1076328 · Žemaitijos Street Q115472976 · Great Synagogue site Q1548437 ·
Vilna Gaon monument Q110475464 · National Gallery of Art Q18405651 · Palace of Concerts and Sports Q7931195 ·
Opera and Ballet Theatre: Q12118147 (building, coordinates, no P18 image) / Q4263961 (organisation, no coordinates)

### Warsaw (Q270)
Royal Castle Q756098 · Sigismund's Column Q958585 · St. John's Archcathedral Q648754 · Barbican Q1108269 ·
Palace of Culture and Science Q167566 · Warszawa Centralna Q693034 · Constitution Square Q5164150 ·
Warsaw Spire Q1357866 · POLIN Museum Q429069 · Nożyk Synagogue Q2915221 · Umschlagplatz Q633284 ·
Ghetto Heroes Monument Q429007

### Kraków (Q31487)
Wawel Castle Q18820 · Wawel Cathedral Q638519 · Main Square Q770631 · Bunkier Sztuki Q11699302 ·
Schindler's Enamel Factory Q286522 · Collegium Maius Q919596 · Remuh Synagogue Q3618

### Prague (Q1085)
Prague Castle Q193369 · St. Vitus Cathedral Q5949 · Charles Bridge Q204871 · Old Town Square Q421678 ·
Astronomical Clock Q729370 · Dancing House Q244816 · Municipal House Q2334312 · Žižkov Television Tower Q1413217 ·
Old Jewish Cemetery Q438026 · Old New Synagogue Q443107 · Pinkas Synagogue Q599211 · Maisel Synagogue Q517766

### Berlin (Q64)
Brandenburg Gate Q82425 · Reichstag Q151897 · Berlin Cathedral Q154563 · Neue Nationalgalerie Q32659772 ·
Berliner Philharmonie Q32653910 · Jewish Museum Q157003 · Memorial to the Murdered Jews of Europe Q160700 ·
Topography of Terror Q819081 · Checkpoint Charlie Q68689 · Humboldt Forum Q20196262

Not started: Rome, Paris, Vienna, Budapest, Riga.

## Findings

- The Vilnius Wedding Palace has no Wikidata item (Nominatim: ~54.6831, 25.2691, no QID within 150 m).
  Replace it in the architecture route with a modernist building that has a QID; the importer must report legacy
  places it cannot match and leave them untouched (the importer role has no DELETE).
- Some items lack Russian labels (e.g. Wawel Castle). Label fallback: Wikidata ru label → ruwiki title → en label.
- Still to resolve: Cloth Hall and St. Mary's Basilica (Kraków), Old and Spanish synagogues, Berlin TV Tower,
  Prague main station.
- Lookup technique: `wbgetentities` with `sites=enwiki&titles=…` and SPARQL `wikibase:around` near known coordinates
  work better than `wbsearchentities`.
- Some items have no P18 image (e.g. Q12118147): need a Commons category / Wikipedia fallback or a documented exception.
- Reordering `route_places` without DELETE under `UNIQUE(route_id, visit_order)`: two-phase update
  (shift by +10000, then set final order).
- Planned neutral theme names (slugs unchanged): history → «История», architecture → «Архитектура»,
  heritage → «Наследие и память». Route titles carry the city name.
- `views.sql`: new columns can be appended to `v_route_details` / `v_route_catalog` keeping `security_invoker`.

## Status of the deliverables

| Deliverable                                                   | Status                                                                  |
| ------------------------------------------------------------- | ----------------------------------------------------------------------- |
| `docs/data-pipeline.md`                                       | Done                                                                    |
| `database/migrations/001_*.sql` + tests, `002_importer_role`  | Done, applied and tested in Testcontainers and Docker (not on the real DB) |
| `data/curation/routes.json`                                   | Done: Vilnius, Warsaw, Kraków, Prague, Berlin, Vienna, Budapest, Riga, Rome, Paris |
| `backend/tools/ThemeTrail.DataImporter` + tests               | Done                                                                    |
| Real `fetch` / `validate` runs, `data/enriched/catalog.json`  | Done on December 7, 2026: 144 places, all with coordinates and free images |
| Applying migrations and import to the author's database       | Pending: needs backup and the author's approval (data-pipeline.md section 9) |

Resolved findings: Q117604261 (ICE Kraków) has no coordinates, replaced by MOCAK (Q11787222) and Corpus Christi
Basilica (Q2084317); Q12118147 has no P18, a CC BY 2.0 Commons file is set through `imageFile`; five places had only
Free Art License images and use other free Commons files; Riga Ghetto (Q698342) has only approximate coordinates and
was left out; Vilnius Wedding Palace stays a legacy, unmatched row. Items added beyond the original candidates were
found with `wbgetentities` by Wikipedia title and `wbsearchentities`, then verified by `fetch`.

## Remaining deliverables (original list)

`docs/data-pipeline.md`; `database/migrations/001_multi_city_enrichment.sql` + tests; `002_importer_role.sql`;
`data/curation/routes.json`; `backend/tools/ThemeTrail.DataImporter` + unit tests; real `fetch`/`validate` runs;
`data/enriched/catalog.json`; migration test in a Testcontainers database.
