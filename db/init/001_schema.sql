-- Spirit Island Tracker schema (MySQL 8.4)
-- Runs automatically on first start of the MySQL container (docker-entrypoint-initdb.d).

SET NAMES utf8mb4;

CREATE TABLE IF NOT EXISTS expansions (
    id          SMALLINT UNSIGNED PRIMARY KEY AUTO_INCREMENT,
    name        VARCHAR(64)  NOT NULL UNIQUE,
    sort_order  SMALLINT     NOT NULL DEFAULT 0
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS spirits (
    id            SMALLINT UNSIGNED PRIMARY KEY AUTO_INCREMENT,
    name          VARCHAR(100) NOT NULL UNIQUE,
    expansion_id  SMALLINT UNSIGNED NOT NULL,
    CONSTRAINT fk_spirits_expansion FOREIGN KEY (expansion_id) REFERENCES expansions (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS adversaries (
    id            SMALLINT UNSIGNED PRIMARY KEY AUTO_INCREMENT,
    name          VARCHAR(100) NOT NULL UNIQUE,
    expansion_id  SMALLINT UNSIGNED NOT NULL,
    CONSTRAINT fk_adversaries_expansion FOREIGN KEY (expansion_id) REFERENCES expansions (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE IF NOT EXISTS scenarios (
    id            SMALLINT UNSIGNED PRIMARY KEY AUTO_INCREMENT,
    name          VARCHAR(100) NOT NULL UNIQUE,
    expansion_id  SMALLINT UNSIGNED NOT NULL,
    CONSTRAINT fk_scenarios_expansion FOREIGN KEY (expansion_id) REFERENCES expansions (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- One row per play of the game.
CREATE TABLE IF NOT EXISTS games (
    id               INT UNSIGNED PRIMARY KEY AUTO_INCREMENT,
    played_on        DATE              NOT NULL,
    player_count     TINYINT UNSIGNED  NOT NULL,
    adversary_id     SMALLINT UNSIGNED NULL,
    adversary_level  TINYINT UNSIGNED  NULL,
    scenario_id      SMALLINT UNSIGNED NULL,
    outcome          ENUM('Victory', 'Defeat') NOT NULL,
    score            SMALLINT          NULL,
    notes            VARCHAR(1000)     NULL,
    created_at       TIMESTAMP         NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT fk_games_adversary FOREIGN KEY (adversary_id) REFERENCES adversaries (id),
    CONSTRAINT fk_games_scenario  FOREIGN KEY (scenario_id)  REFERENCES scenarios (id),
    CONSTRAINT chk_games_players  CHECK (player_count BETWEEN 1 AND 6),
    CONSTRAINT chk_games_level    CHECK (adversary_level IS NULL OR adversary_level BETWEEN 0 AND 6),
    INDEX ix_games_played_on (played_on),
    INDEX ix_games_adversary (adversary_id, adversary_level)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Spirits played in a game (a player may run more than one spirit, so this is
-- separate from player_count).
CREATE TABLE IF NOT EXISTS game_spirits (
    game_id    INT UNSIGNED      NOT NULL,
    spirit_id  SMALLINT UNSIGNED NOT NULL,
    PRIMARY KEY (game_id, spirit_id),
    CONSTRAINT fk_gs_game   FOREIGN KEY (game_id)   REFERENCES games (id) ON DELETE CASCADE,
    CONSTRAINT fk_gs_spirit FOREIGN KEY (spirit_id) REFERENCES spirits (id),
    INDEX ix_gs_spirit (spirit_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
