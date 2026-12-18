-- ADR-0024: a consumer inserts the message id in the same transaction as its work; a duplicate key means "seen".
CREATE TABLE inbox (
    message_id  uuid        PRIMARY KEY,
    received_at timestamptz NOT NULL
);
