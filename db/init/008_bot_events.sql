-- Bot runs now arrive as events (bots.events, one per game). The projection upserts a run by
-- its key and inserts each game once per (run, index), so redelivered events change nothing.
-- Runs uploaded before this have no key (NULL; a UNIQUE index allows many NULLs).
-- Idempotent: the migration job runs on every deploy.

SET NAMES utf8mb4;

SET @has := (SELECT COUNT(*) FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'bot_runs' AND COLUMN_NAME = 'run_key');
SET @sql := IF(@has = 0,
    'ALTER TABLE bot_runs ADD COLUMN run_key VARCHAR(64) NULL AFTER id, ADD UNIQUE INDEX ux_bot_runs_run_key (run_key)',
    'DO 0');
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

SET @has := (SELECT COUNT(*) FROM information_schema.COLUMNS
              WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'bot_games' AND COLUMN_NAME = 'game_index');
SET @sql := IF(@has = 0,
    'ALTER TABLE bot_games ADD COLUMN game_index INT UNSIGNED NULL AFTER run_id, ADD UNIQUE INDEX ux_bot_games_run_index (run_id, game_index)',
    'DO 0');
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

-- bot_live_runs (006) is no longer used: live reports are on the bots.live topic. Left in
-- place so a rollback to the previous version still works; a later migration can drop it.
