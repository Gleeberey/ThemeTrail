#!/bin/sh
# Applies the database migrations (database/migrations/NNN_*.sql) that are not yet recorded
# in public.schema_migrations. Runs as the one-shot "migrate" service on every
# `docker compose up`, before the importer, so a release that ships a new migration also
# upgrades an existing database volume (initdb scripts only run on an empty volume).
#
# - A fresh volume records the migrations it ran at initdb (95-record-migrations.sh),
#   so only newer ones run here.
# - Each migration file manages its own transaction (BEGIN ... COMMIT).
# - A database created before this tracking existed has an empty table: it is baselined
#   to MIGRATE_BASELINE (the last migration already applied, e.g. 006). Without the
#   variable it is baselined to 006 only when 006's tables exist; otherwise it stops.
set -eu
: "${PGPASSWORD:?PGPASSWORD must be set}"
dir=${MIGRATIONS_DIR:-/migrations}
# Keep the output to what this script reports (and warnings or errors).
export PGOPTIONS="${PGOPTIONS:-} -c client_min_messages=warning"

q() { psql -v ON_ERROR_STOP=1 -X -q -At "$@"; }

q -c "CREATE TABLE IF NOT EXISTS public.schema_migrations (
        version    VARCHAR(10) PRIMARY KEY,
        name       TEXT        NOT NULL,
        applied_at TIMESTAMPTZ NOT NULL DEFAULT now())"

record() {
  printf "INSERT INTO public.schema_migrations (version, name) VALUES (:'v', :'n') ON CONFLICT (version) DO NOTHING;\n" |
    q -v v="$1" -v n="$2"
}

if [ "$(q -c 'SELECT count(*) FROM public.schema_migrations')" -eq 0 ] &&
  [ "$(q -c "SELECT to_regclass('public.cities') IS NOT NULL")" = t ]; then
  baseline=${MIGRATE_BASELINE:-}
  if [ -z "$baseline" ] && [ "$(q -c "SELECT to_regclass('public.city_translations') IS NOT NULL")" = t ]; then
    baseline=006
  fi
  if [ -z "$baseline" ]; then
    echo "The schema exists but no migrations are recorded. Set MIGRATE_BASELINE to the last" >&2
    echo "migration already applied to this database (for example 005) and run again." >&2
    exit 1
  fi
  echo "Existing database without migration history: recording 001..$baseline as applied."
  for f in "$dir"/[0-9][0-9][0-9]_*.sql; do
    [ -e "$f" ] || continue
    file=$(basename "$f")
    case "$file" in *_tests.sql) continue ;; esac
    v=${file%%_*}
    [ "$(expr "$v" + 0)" -le "$(expr "$baseline" + 0)" ] && record "$v" "baseline:$file"
  done
fi

applied=0
for f in "$dir"/[0-9][0-9][0-9]_*.sql; do
  [ -e "$f" ] || continue
  file=$(basename "$f")
  case "$file" in *_tests.sql) continue ;; esac
  v=${file%%_*}
  done_count=$(printf "SELECT count(*) FROM public.schema_migrations WHERE version = :'v';\n" | q -v v="$v")
  [ "$done_count" -eq 0 ] || continue
  echo "Applying $file"
  q -f "$f"
  record "$v" "$file"
  applied=$((applied + 1))
done

echo "Migrations: $applied applied, $(q -c 'SELECT count(*) FROM public.schema_migrations') recorded."
