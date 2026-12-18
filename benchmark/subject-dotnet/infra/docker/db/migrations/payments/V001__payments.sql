CREATE TABLE payments (
    id              uuid          PRIMARY KEY,
    loan_id         uuid          NOT NULL,
    amount          numeric(19,4) NOT NULL,
    currency        char(3)       NOT NULL,
    received_on     date          NOT NULL,
    idempotency_key text          NOT NULL UNIQUE,
    request_hash    text          NOT NULL,
    created_at      timestamptz   NOT NULL
);

-- One row per payment: where the allocation saga stands (ADR-0023).
CREATE TABLE payment_sagas (
    id               uuid          PRIMARY KEY,
    payment_id       uuid          NOT NULL UNIQUE REFERENCES payments (id),
    command_id       uuid          NOT NULL,
    state            text          NOT NULL,
    step             text          NOT NULL,
    attempts         int           NOT NULL DEFAULT 0,
    deadline         timestamptz,
    version          bigint        NOT NULL,
    applied_amount   numeric(19,4),
    excess_amount    numeric(19,4),
    rejection_reason text,
    failure_reason   text,
    created_at       timestamptz   NOT NULL,
    updated_at       timestamptz   NOT NULL
);

-- The saga sweeper only looks at sagas that are waiting for loan-service.
CREATE INDEX payment_sagas_due ON payment_sagas (deadline) WHERE state = 'AWAITING_LOAN';

-- The id is derived from the saga id and saga_id is unique: a saga never refunds twice.
CREATE TABLE refunds (
    id         uuid          PRIMARY KEY,
    payment_id uuid          NOT NULL REFERENCES payments (id),
    saga_id    uuid          NOT NULL UNIQUE REFERENCES payment_sagas (id),
    amount     numeric(19,4) NOT NULL,
    currency   char(3)       NOT NULL,
    cause      text          NOT NULL,
    status     text          NOT NULL,
    attempts   int           NOT NULL DEFAULT 0,
    last_error text,
    created_at timestamptz   NOT NULL,
    issued_at  timestamptz
);

CREATE INDEX refunds_pending ON refunds (created_at) WHERE status = 'PENDING';
