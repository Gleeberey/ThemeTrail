#!/bin/sh
# Runs once, when the database volume is first created, after the mounted migrations:
# records them in public.schema_migrations so the migrate service (migrate.sh) applies
# only migrations that are newer than this volume.
set -eu
psql -v ON_ERROR_STOP=1 -X -q --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" -c "
  CREATE TABLE IF NOT EXISTS public.schema_migrations (
    version    VARCHAR(10) PRIMARY KEY,
    name       TEXT        NOT NULL,
    applied_at TIMESTAMPTZ NOT NULL DEFAULT now())"

for f in /docker-entrypoint-initdb.d/*-migration-[0-9][0-9][0-9].sql; do
  [ -e "$f" ] || continue
  v=${f##*-migration-}
  v=${v%.sql}
  printf "INSERT INTO public.schema_migrations (version, name) VALUES (:'v', :'n') ON CONFLICT (version) DO NOTHING;\n" |
    psql -v ON_ERROR_STOP=1 -X -q --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
      -v v="$v" -v n="initdb:$(basename "$f")"
done
