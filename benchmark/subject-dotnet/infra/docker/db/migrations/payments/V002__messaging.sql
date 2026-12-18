-- Full envelopes, addressed: payments-service publishes to loan.commands.v1 and payment.events.v1.
CREATE TABLE outbox (
    id           uuid        PRIMARY KEY,
    topic        text        NOT NULL,
    message_key  text        NOT NULL,
    event_type   text        NOT NULL,
    payload      jsonb       NOT NULL,
    headers      jsonb       NOT NULL,
    occurred_at  timestamptz NOT NULL,
    published_at timestamptz,
    attempts     int         NOT NULL DEFAULT 0
);

CREATE INDEX outbox_unpublished ON outbox (occurred_at) WHERE published_at IS NULL;

CREATE TABLE inbox (
    message_id  uuid        PRIMARY KEY,
    received_at timestamptz NOT NULL
);

-- What payments-service knows about loans, from loan.events.v1. It never reads loan-service tables (ADR-0022).
CREATE TABLE loan_view (
    loan_id    uuid        PRIMARY KEY,
    currency   char(3),
    state      text        NOT NULL,
    updated_at timestamptz NOT NULL
);
