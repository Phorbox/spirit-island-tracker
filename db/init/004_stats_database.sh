#!/bin/bash
# Gives the stats service its own database and user (database-per-service).
# The stats service creates its own tables on startup.
# Runs during MySQL's first-start init (local socket only), or from the migration job
# with MYSQL_HOST set. Safe to run repeatedly.
set -euo pipefail

: "${STATS_DB_PASSWORD:?STATS_DB_PASSWORD must be set}"

if [[ -n "${MYSQL_HOST:-}" ]]; then
    target=(-h "$MYSQL_HOST" -P "${MYSQL_PORT:-3306}")
else
    target=(--protocol=socket)
fi

mysql "${target[@]}" -uroot -p"${MYSQL_ROOT_PASSWORD}" <<-SQL
    CREATE DATABASE IF NOT EXISTS spirit_stats CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;
    CREATE USER IF NOT EXISTS 'stats'@'%' IDENTIFIED BY '${STATS_DB_PASSWORD}';
    ALTER USER 'stats'@'%' IDENTIFIED BY '${STATS_DB_PASSWORD}';
    GRANT ALL PRIVILEGES ON spirit_stats.* TO 'stats'@'%';
    FLUSH PRIVILEGES;
SQL
