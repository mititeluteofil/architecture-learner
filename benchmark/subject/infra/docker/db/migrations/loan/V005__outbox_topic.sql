-- ADR-0021: loan-service now publishes to two topics, loan.events.v1 and loan.replies.v1.
ALTER TABLE outbox ADD COLUMN topic text NOT NULL DEFAULT 'loan.events.v1';
