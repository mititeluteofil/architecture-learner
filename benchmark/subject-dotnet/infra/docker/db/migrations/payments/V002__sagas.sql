-- ADR-0023: the persisted PaymentAllocationSaga. attempts counts resends while awaiting the loan and failed refunds
-- while a refund is pending; deadline is when the sweeper acts next; version is the optimistic lock.
CREATE TABLE payment_sagas (
    id         uuid        PRIMARY KEY,
    payment_id uuid        NOT NULL UNIQUE REFERENCES payments (id),
    state      text        NOT NULL,
    step       text        NOT NULL,
    attempts   int         NOT NULL,
    deadline   timestamptz,
    version    bigint      NOT NULL
);

CREATE INDEX payment_sagas_due ON payment_sagas (deadline) WHERE deadline IS NOT NULL;
