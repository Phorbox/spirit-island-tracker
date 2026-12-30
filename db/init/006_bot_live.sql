-- Bot runs in progress: each runner reports its latest state every few seconds (upsert by
-- run_key), and the /bots page shows them live. Rows are short-lived; old ones are pruned.

SET NAMES utf8mb4;

CREATE TABLE IF NOT EXISTS bot_live_runs (
    run_key     VARCHAR(64)  NOT NULL PRIMARY KEY,   -- chosen by the runner, unique per worker
    session_key VARCHAR(64)  NOT NULL,               -- workers started together share one
    label       VARCHAR(64)  NOT NULL,               -- e.g. "first move 2"
    status      VARCHAR(16)  NOT NULL,               -- running | won | stopped | finished
    started_at  TIMESTAMP(3) NOT NULL,
    updated_at  TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
    state       JSON         NOT NULL,               -- progress, best, last attempt, recent attempts
    INDEX ix_bot_live_updated (updated_at),
    INDEX ix_bot_live_session (session_key)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
