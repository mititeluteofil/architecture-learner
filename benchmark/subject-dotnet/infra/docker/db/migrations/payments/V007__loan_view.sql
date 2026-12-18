-- ADR-0022: what payments-service knows about a loan, learned from loan.events.v1. It never reads loan tables.
CREATE TABLE loan_view (
    loan_id    uuid        PRIMARY KEY,
    currency   char(3),
    state      text        NOT NULL,
    updated_at timestamptz NOT NULL
);
