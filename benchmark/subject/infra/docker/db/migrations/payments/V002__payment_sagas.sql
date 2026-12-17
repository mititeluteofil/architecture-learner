-- ADR-0023: one persisted saga per payment. "version" is the optimistic lock.
CREATE TABLE payment_sagas (
    id         uuid           PRIMARY KEY,
    payment_id uuid           NOT NULL UNIQUE REFERENCES payments (id),
    state      text           NOT NULL,
    step       text           NOT NULL,
    attempts   int            NOT NULL DEFAULT 0,
    deadline   timestamptz,
    version    bigint         NOT NULL,
    command_id uuid,
    applied    numeric(19, 4),
    excess     numeric(19, 4),
    refunded   numeric(19, 4),
    reason     text,
    created_at timestamptz    NOT NULL,
    updated_at timestamptz    NOT NULL
);

CREATE INDEX payment_sagas_timeout ON payment_sagas (deadline) WHERE state = 'AWAITING_LOAN';
