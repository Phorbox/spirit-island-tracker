-- Bot runs can be for one aspect of a spirit (the spirit/aspect test matrix uploads one run per
-- combination). NULL means the base spirit. Idempotent: the migration job runs on every deploy.

SET NAMES utf8mb4;

SET @has_aspect := (SELECT COUNT(*) FROM information_schema.COLUMNS
                     WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'bot_runs' AND COLUMN_NAME = 'aspect');
SET @sql := IF(@has_aspect = 0,
    'ALTER TABLE bot_runs ADD COLUMN aspect VARCHAR(48) NULL AFTER spirits',
    'DO 0');
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
