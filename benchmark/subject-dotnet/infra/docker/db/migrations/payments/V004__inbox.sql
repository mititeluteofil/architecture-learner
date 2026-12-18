-- ADR-0024: every consumer records the message it handles in the same transaction as the work.
CREATE TABLE inbox (
    message_id  uuid        PRIMARY KEY,
    received_at timestamptz NOT NULL
);
