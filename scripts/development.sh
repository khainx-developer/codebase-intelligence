#!/usr/bin/env bash
# Starts only Postgres in Docker, for development. Run the API, Worker and web app from your IDE or with dotnet run.
#
#   scripts/development.sh up       start Postgres and wait until it is healthy
#   scripts/development.sh down     stop Postgres (the data is kept)
#   scripts/development.sh status   show Postgres
#
# Postgres listens on localhost:5432 (user ci, database codebase_intelligence), which the appsettings already use.
# For the whole release mode, use scripts/docker.sh or scripts/host.sh.

set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

log() { printf '%s\n' "$*"; }
die() { printf 'error: %s\n' "$*" >&2; exit 1; }

compose() { (cd "$ROOT" && docker compose "$@"); }

command -v docker >/dev/null || die "docker is not on PATH"

case "${1:-}" in
  up)
    compose up -d --wait postgres || die "Postgres did not become healthy; see: docker compose ps"
    log "Postgres is ready at localhost:5432 (database codebase_intelligence, user ci)"
    ;;
  down)
    compose stop postgres
    ;;
  status)
    compose ps postgres
    ;;
  *)
    die "usage: scripts/development.sh up|down|status"
    ;;
esac
