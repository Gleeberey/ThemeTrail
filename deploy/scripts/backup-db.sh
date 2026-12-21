#!/bin/sh
# PostgreSQL backup of the ThemeTrail stack, verified by restoring it into a scratch database.
#
#   deploy/scripts/backup-db.sh
#
# Settings (environment): COMPOSE_PROJECT (default themetrail), BACKUP_DIR
# (default $HOME/themetrail-backups), KEEP_DAYS (default 14; older dumps are removed).
#
# Daily on the server (crontab -e as the deploy user):
#   15 3 * * * /opt/themetrail/deploy/scripts/backup-db.sh >> $HOME/themetrail-backups/backup.log 2>&1
#
# Restore a dump into the running database (replaces the existing objects):
#   docker exec -i "$(docker ps -q -f label=com.docker.compose.project=themetrail -f label=com.docker.compose.service=db)" \
#     sh -c 'pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --clean --if-exists' < themetrail-<time>.dump
set -eu
project=${COMPOSE_PROJECT:-themetrail}
dir=${BACKUP_DIR:-$HOME/themetrail-backups}
keep_days=${KEEP_DAYS:-14}

db=$(docker ps -q \
  --filter "label=com.docker.compose.project=$project" \
  --filter "label=com.docker.compose.service=db")
if [ -z "$db" ]; then
  echo "No running database container for project '$project': nothing to back up."
  exit 0
fi

mkdir -p "$dir"
file="$dir/themetrail-$(date -u +%Y%m%dT%H%M%SZ).dump"
docker exec "$db" sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc' > "$file.part"

# Restore check: the dump must load into an empty database and contain the catalogue.
check="restore_check_$$"
cleanup() {
  docker exec "$db" sh -c "dropdb -U \"\$POSTGRES_USER\" --if-exists $check" > /dev/null 2>&1 || true
  rm -f "$file.part"
}
trap cleanup EXIT
docker exec "$db" sh -c "createdb -U \"\$POSTGRES_USER\" $check"
docker exec -i "$db" sh -c "pg_restore -U \"\$POSTGRES_USER\" -d $check --no-owner --no-privileges --exit-on-error" < "$file.part"
cities=$(docker exec "$db" sh -c "psql -U \"\$POSTGRES_USER\" -d $check -XAtc 'SELECT count(*) FROM public.cities'")
if [ "$cities" -le 0 ]; then
  echo "Restore check failed: the restored copy has no cities." >&2
  exit 1
fi

mv "$file.part" "$file"
find "$dir" -name 'themetrail-*.dump' -type f -mtime +"$keep_days" -delete
echo "Backup $file ($(du -h "$file" | cut -f1)); restore check passed: $cities cities."
