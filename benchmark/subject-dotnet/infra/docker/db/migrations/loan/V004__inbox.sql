-- ADR-0024: every consumer records the message it handles in the same transaction as the work.
-- message_id is the commandId of the command, so a resend (new envelope id, same commandId) is still a duplicate.
CREATE TABLE inbox (
    message_id  uuid        PRIMARY KEY,
    received_at timestamptz NOT NULL
);
