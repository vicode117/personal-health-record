-- Runs on first initialization of the database volume (docker-entrypoint-initdb.d).
CREATE EXTENSION IF NOT EXISTS vector;
