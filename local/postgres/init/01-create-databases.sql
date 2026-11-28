-- Runs once, the first time the Postgres volume is created.
-- One database per service. Analytics uses DynamoDB, so it has none.
-- To re-run: docker compose down -v   (this deletes all local data)
-- On AWS RDS this file is not used: EF Core migrations create each database if it is missing.
CREATE DATABASE users_db;
CREATE DATABASE activity_db;
CREATE DATABASE challenge_db;
CREATE DATABASE integration_db;
CREATE DATABASE recommendation_db;
