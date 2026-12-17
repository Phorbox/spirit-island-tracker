-- Transactional outbox: events are written in the same transaction as the game,
-- then relayed to Kafka by the API's OutboxRelay. Nothing is lost if Kafka is down.

CREATE TABLE IF NOT EXISTS outbox (
    id            BIGINT UNSIGNED PRIMARY KEY AUTO_INCREMENT,
    event_id      CHAR(36)     NOT NULL UNIQUE,
    topic         VARCHAR(100) NOT NULL,
    message_key   VARCHAR(100) NOT NULL,
    event_type    VARCHAR(50)  NOT NULL,
    payload       JSON         NOT NULL,
    created_at    TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
    published_at  TIMESTAMP(3) NULL,
    attempts      INT UNSIGNED NOT NULL DEFAULT 0,
    last_error    VARCHAR(500) NULL,
    INDEX ix_outbox_pending (published_at, id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
