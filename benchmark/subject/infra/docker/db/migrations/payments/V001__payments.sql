CREATE TABLE payments (
    id              uuid          PRIMARY KEY,
    loan_id         uuid          NOT NULL,
    amount          numeric(19,4) NOT NULL,
    currency        char(3)       NOT NULL,
    received_on     date          NOT NULL,
    -- set from the loan's reply; in the loan's currency, which is the payment's currency (no conversion in v1)
    applied_amount  numeric(19,4),
    excess_amount   numeric(19,4),
    rejection_reason text,
    created_at      timestamptz   NOT NULL,
    updated_at      timestamptz   NOT NULL
);

CREATE INDEX payments_loan ON payments (loan_id);

-- A refund is internal to payments-service (RefundGateway) and a step of its own, so it can fail and be retried.
CREATE TABLE refunds (
    id         uuid          PRIMARY KEY,
    payment_id uuid          NOT NULL REFERENCES payments (id),
    amount     numeric(19,4) NOT NULL,
    currency   char(3)       NOT NULL,
    reason     text          NOT NULL,
    status     text          NOT NULL,
    attempts   int           NOT NULL DEFAULT 0,
    created_at timestamptz   NOT NULL,
    updated_at timestamptz   NOT NULL
);

CREATE UNIQUE INDEX refunds_payment ON refunds (payment_id);
