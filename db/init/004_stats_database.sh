#!/bin/bash
# Gives the stats service its own database and user (database-per-service).
# The stats service creates its own tables on startup.
# Runs during MySQL's first-start init, when only the local socket is open.
set -euo pipefail

: "${STATS_DB_PASSWORD:?STATS_DB_PASSWORD must be set}"

mysql --protocol=socket -uroot -p"${MYSQL_ROOT_PASSWORD}" <<-SQL
    CREATE DATABASE IF NOT EXISTS spirit_stats CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;
    CREATE USER IF NOT EXISTS 'stats'@'%' IDENTIFIED BY '${STATS_DB_PASSWORD}';
    GRANT ALL PRIVILEGES ON spirit_stats.* TO 'stats'@'%';
    FLUSH PRIVILEGES;
SQL
