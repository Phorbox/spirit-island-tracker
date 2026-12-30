-- Bot games: played by bots against the Spirit Island rules engine (the headless runner).
-- Kept apart from `games` (real plays), so bot results can never mix into player stats.

SET NAMES utf8mb4;

-- One upload: a batch of games by one bot version with one setup. Runs in order are the
-- training history.
CREATE TABLE IF NOT EXISTS bot_runs (
    id               INT UNSIGNED PRIMARY KEY AUTO_INCREMENT,
    bot              VARCHAR(64)  NOT NULL,
    bot_version      VARCHAR(64)  NOT NULL,
    spirits          VARCHAR(400) NOT NULL,       -- comma-separated engine identifiers
    boards           VARCHAR(100) NOT NULL,
    adversary        VARCHAR(100) NULL,
    adversary_level  TINYINT UNSIGNED NULL,
    incomplete_games INT UNSIGNED NOT NULL DEFAULT 0,   -- games the runner couldn't finish (not stored)
    created_at       TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
    INDEX ix_bot_runs_bot (bot, bot_version, id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- One finished game, with the end-of-game metrics from the engine.
CREATE TABLE IF NOT EXISTS bot_games (
    id                   BIGINT UNSIGNED PRIMARY KEY AUTO_INCREMENT,
    run_id               INT UNSIGNED NOT NULL,
    seed                 INT NOT NULL,
    result               VARCHAR(48) NOT NULL,     -- engine result, e.g. WinFearVictory, LoseTooMuchBlight
    win                  BOOLEAN NOT NULL,
    turns                SMALLINT UNSIGNED NOT NULL,
    decisions            INT UNSIGNED NOT NULL,
    duration_ms          INT UNSIGNED NOT NULL,
    fear_generated       SMALLINT UNSIGNED NULL,
    fear_cards_earned    SMALLINT UNSIGNED NULL,
    terror_level         TINYINT UNSIGNED NULL,
    invader_stage        TINYINT UNSIGNED NULL,
    blight_on_island     SMALLINT UNSIGNED NULL,
    blight_card_flipped  BOOLEAN NULL,
    explorers            SMALLINT UNSIGNED NULL,
    towns                SMALLINT UNSIGNED NULL,
    cities               SMALLINT UNSIGNED NULL,
    dahan                SMALLINT UNSIGNED NULL,
    timeline             JSON NULL,                -- per turn: fear, blight, explorers, towns, cities, dahan
    CONSTRAINT fk_bot_games_run FOREIGN KEY (run_id) REFERENCES bot_runs (id) ON DELETE CASCADE,
    INDEX ix_bot_games_run (run_id),
    INDEX ix_bot_games_result (result)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
