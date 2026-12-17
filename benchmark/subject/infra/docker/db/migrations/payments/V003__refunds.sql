CREATE TABLE refunds (
    id           uuid           PRIMARY KEY,
    payment_id   uuid           NOT NULL REFERENCES payments (id),
    saga_id      uuid           NOT NULL REFERENCES payment_sagas (id),
    amount       numeric(19, 4) NOT NULL CHECK (amount > 0),
    currency     char(3)        NOT NULL,
    status       text           NOT NULL,
    attempts     int            NOT NULL DEFAULT 0,
    requested_at timestamptz    NOT NULL,
    issued_at    timestamptz
);

CREATE INDEX refunds_requested ON refunds (requested_at) WHERE status = 'REQUESTED';
