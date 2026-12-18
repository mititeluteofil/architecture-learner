CREATE TABLE loans (
    id               uuid          PRIMARY KEY,
    borrower_id      uuid          NOT NULL,
    principal_amount numeric(19,4) NOT NULL,
    currency         char(3)       NOT NULL,
    annual_rate      numeric(7,4)  NOT NULL,
    term_months      int           NOT NULL,
    state            text          NOT NULL,
    state_since      date,
    days_past_due    int           NOT NULL DEFAULT 0,
    version          bigint        NOT NULL,
    created_at       timestamptz   NOT NULL,
    updated_at       timestamptz   NOT NULL
);

CREATE TABLE installments (
    loan_id        uuid          NOT NULL REFERENCES loans (id),
    number         int           NOT NULL,
    due_date       date          NOT NULL,
    principal_due  numeric(19,4) NOT NULL,
    interest_due   numeric(19,4) NOT NULL,
    principal_paid numeric(19,4) NOT NULL,
    interest_paid  numeric(19,4) NOT NULL,
    PRIMARY KEY (loan_id, number)
);
