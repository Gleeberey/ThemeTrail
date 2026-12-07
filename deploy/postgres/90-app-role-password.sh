#!/bin/sh
# Runs once, after the SQL scripts, when the database volume is first created.
# Gives the read-only API role and the importer role passwords taken from the environment.
set -eu
: "${APP_DB_PASSWORD:?APP_DB_PASSWORD must be set}"
: "${IMPORTER_DB_PASSWORD:?IMPORTER_DB_PASSWORD must be set}"
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
  -v app_pwd="$APP_DB_PASSWORD" -v importer_pwd="$IMPORTER_DB_PASSWORD" <<'SQL'
ALTER ROLE themetrail_app WITH LOGIN PASSWORD :'app_pwd';
ALTER ROLE themetrail_importer WITH LOGIN PASSWORD :'importer_pwd';
SQL
