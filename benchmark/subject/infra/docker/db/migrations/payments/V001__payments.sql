CREATE TABLE payments (
    id          uuid           PRIMARY KEY,
    loan_id     uuid           NOT NULL,
    amount      numeric(19, 4) NOT NULL CHECK (amount > 0),
    currency    char(3)        NOT NULL,
    received_on date           NOT NULL,
    created_at  timestamptz    NOT NULL
);

CREATE INDEX payments_loan ON payments (loan_id);
