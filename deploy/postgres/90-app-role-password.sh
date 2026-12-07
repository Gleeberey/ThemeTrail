#!/bin/sh
# Runs once, after the SQL scripts, when the database volume is first created.
# Gives the read-only API role a password taken from the environment.
set -eu
: "${APP_DB_PASSWORD:?APP_DB_PASSWORD must be set}"
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
  -v pwd="$APP_DB_PASSWORD" <<'SQL'
ALTER ROLE themetrail_app WITH LOGIN PASSWORD :'pwd';
SQL
