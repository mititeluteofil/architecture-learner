-- Runs once, on a fresh data directory (docker-entrypoint-initdb.d), as the container's superuser.
-- payments-service gets its own login and its own schema on the same Postgres server (ADR-0022): it has no
-- rights on loan-service's schema, and loan-service's tables are not in its search path.
CREATE ROLE payments LOGIN PASSWORD 'payments';
CREATE SCHEMA payments AUTHORIZATION payments;
ALTER ROLE payments SET search_path = payments;
