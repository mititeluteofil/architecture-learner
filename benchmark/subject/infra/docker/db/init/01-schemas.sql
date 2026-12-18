-- ADR-0022: one Postgres server, one schema and one user per bounded context. Runs once, against POSTGRES_DB, when
-- the data directory is created (compose mounts this folder at /docker-entrypoint-initdb.d).
-- Each user owns its schema and has no privilege on the other one, so payments-service cannot read loan tables.
-- The role-level search_path makes the unqualified table names in the migrations land in the owner's schema.
CREATE ROLE loan LOGIN PASSWORD 'loan';
CREATE ROLE payments LOGIN PASSWORD 'payments';

CREATE SCHEMA loan AUTHORIZATION loan;
CREATE SCHEMA payments AUTHORIZATION payments;

ALTER ROLE loan SET search_path = loan;
ALTER ROLE payments SET search_path = payments;

-- Nobody builds objects in public; Postgres 15+ already withholds CREATE on it, this makes it explicit.
REVOKE ALL ON SCHEMA public FROM PUBLIC;
