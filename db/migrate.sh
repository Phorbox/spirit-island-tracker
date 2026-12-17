#!/bin/bash
# Applies db/init/* to a running MySQL server. Every script is idempotent
# (CREATE ... IF NOT EXISTS, INSERT IGNORE), so this runs on every deploy.
# Used by the Kubernetes migration Job; Docker Compose uses the same scripts
# through MySQL's first-start init instead.
set -euo pipefail

: "${MYSQL_HOST:?}" "${MYSQL_ROOT_PASSWORD:?}" "${MYSQL_DATABASE:=spirit_tracker}"
export MYSQL_PWD="$MYSQL_ROOT_PASSWORD"
conn=(-h "$MYSQL_HOST" -P "${MYSQL_PORT:-3306}" -uroot)

echo "Waiting for MySQL at $MYSQL_HOST..."
for _ in $(seq 1 60); do
    mysqladmin "${conn[@]}" ping --silent 2>/dev/null && break
    sleep 5
done
mysqladmin "${conn[@]}" ping --silent

for f in /migrations/*; do
    echo "Applying $(basename "$f")"
    case "$f" in
        *.sql) mysql "${conn[@]}" "$MYSQL_DATABASE" < "$f" ;;
        *.sh)  bash "$f" ;;
    esac
done
echo "Migrations complete."
