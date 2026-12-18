-- ADR-0022: what payments-service has learned from loan.events.v1. A cache only: it never decides a payment, and
-- payments-service never reads loan tables.
CREATE TABLE loan_view (
    loan_id    uuid        PRIMARY KEY,
    currency   char(3)     NOT NULL,
    state      text        NOT NULL,
    updated_at timestamptz NOT NULL
);
