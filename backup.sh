#!/usr/bin/env bash
# Backs up the recipes database and photos to the external HDD.
# Cron runs it every night at 03:30. Running it by hand is safe too.
set -euo pipefail

APP_DIR="$(cd "$(dirname "$0")" && pwd)"   # the folder this script lives in (~/apps/recipes)
DATA="$APP_DIR/data"
MOUNT=/mnt/backup
DEST="$MOUNT/recipes"                       # only this folder on the HDD is ever touched
KEEP_DAYS=30
STAMP="$(date +%F_%H%M)"                    # e.g. 2026-11-23_0330

log() { echo "$(date '+%F %T') $*"; }

# 1. Safety checks: stop instead of writing to the wrong place.
if ! mountpoint -q "$MOUNT"; then
  log "ERROR: $MOUNT is not mounted. Is the HDD plugged in? No backup made."
  exit 1
fi
if [ ! -f "$DATA/recipes.db" ]; then
  log "ERROR: $DATA/recipes.db not found. No backup made."
  exit 1
fi

mkdir -p "$DEST/db" "$DEST/photos"

# 2. Database: sqlite3's .backup makes a consistent copy even while the app is writing.
DB_FILE="$DEST/db/recipes-$STAMP.db"
log "Backing up database to $DB_FILE"
sqlite3 "$DATA/recipes.db" ".backup '$DB_FILE'"

# Check the copy opens and isn't corrupt (prints "ok" when it's fine).
CHECK="$(sqlite3 "$DB_FILE" 'PRAGMA integrity_check;')"
if [ "$CHECK" != "ok" ]; then
  log "ERROR: integrity check failed for $DB_FILE: $CHECK"
  exit 1
fi

# 3. Photos: copy new and changed files. -r = recursive, -t = keep modification times.
# Not -a: exFAT has no Linux owners or permissions. No --delete: a photo deleted
# in the app stays in the backup.
log "Syncing photos"
if [ -d "$DATA/photos" ]; then
  rsync -rt "$DATA/photos/" "$DEST/photos/"
fi

# 4. Retention: delete database backups older than KEEP_DAYS, only in our db folder.
find "$DEST/db" -name 'recipes-*.db' -mtime +"$KEEP_DAYS" -delete

log "Done. $(ls "$DEST/db" | wc -l) database backups, $(du -sh "$DEST" | cut -f1) total."
