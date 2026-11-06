#!/usr/bin/env bash
# Uso: PGPORT=54329 PGUSER=postgres supabase/tests/run.sh
# Crea una base limpia "upark_test", aplica arnés + migraciones + seed y corre las pruebas SQL.
set -euo pipefail
cd "$(dirname "$0")/.."
export PGPORT="${PGPORT:-54329}" PGUSER="${PGUSER:-postgres}"
DB=upark_test
psql -v ON_ERROR_STOP=1 -q -d postgres -c "drop database if exists $DB" -c "create database $DB"
P="psql -v ON_ERROR_STOP=1 -q -t -A -d $DB"
$P -f tests/00_harness.sql
for f in migrations/*.sql; do echo "== $f"; $P -f "$f" 2>&1 | grep -v -E "NOTICE:  extension|WARNING|HINT" || true; done
echo "== seed.sql"; $P -f seed.sql
fail=0
for t in tests/0[1-9]*.sql tests/[1-9]*.sql; do
  echo "== $t"
  if ! $P -f "$t"; then fail=1; echo "FALLÓ $t"; fi
done
exit $fail
