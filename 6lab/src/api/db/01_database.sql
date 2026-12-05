-- =====================================================================
-- «Муркет» — 01: роль и база данных (запускать один раз под суперпользователем)
--
--   psql -h 127.0.0.1 -p 5432 -U postgres -d postgres -f 01_database.sql
--
-- Роль murket — владелец БД приложения. Тестам отдельные права не нужны:
-- юнит-тесты и зоны B-01…B-22 работают без БД, зона B-23 использует уже
-- готовую базу (см. tests/integration/TestKit).
-- =====================================================================

SELECT 'CREATE ROLE murket LOGIN PASSWORD ''murket'''
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'murket')\gexec

SELECT 'CREATE DATABASE murket OWNER murket'
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'murket')\gexec

ALTER DATABASE murket OWNER TO murket;
