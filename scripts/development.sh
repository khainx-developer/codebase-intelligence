#!/usr/bin/env bash
# Local development: starts only Postgres and TEI in Docker. Run the API, Worker and web app yourself
# with dotnet run and npm run dev. For the whole stack in Docker, use scripts/release.sh.
#
#   scripts/development.sh start    start Postgres and TEI (bge-small-en-v1.5) and wait until both are healthy
#   scripts/development.sh stop     stop Postgres and TEI (containers and data are kept)
#   scripts/development.sh status   show Postgres and TEI

set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

log() { printf '%s\n' "$*"; }
die() { printf 'error: %s\n' "$*" >&2; exit 1; }

compose() { (cd "$ROOT" && docker compose --profile tei "$@"); }

case "${1:-}" in
  start)
    command -v docker >/dev/null || die "docker is not on PATH"
    log "Starting Postgres and TEI..."
    compose up -d --wait postgres tei || die "Postgres or TEI did not become healthy; see: docker compose ps"
    log ""
    log "Ready:"
    log "  Postgres  localhost:5432"
    log "  TEI       http://localhost:8080  (bge-small-en-v1.5)"
    log "  Next      run the API, Worker and web app, with Embedding__Provider=tei to use TEI"
    ;;
  stop)
    command -v docker >/dev/null || die "docker is not on PATH"
    compose stop postgres tei
    ;;
  status)
    command -v docker >/dev/null || die "docker is not on PATH"
    compose ps postgres tei
    if curl -fsS -o /dev/null --max-time 2 http://localhost:8080/health; then
      log "TEI health: OK"
    else
      log "TEI health: not answering"
    fi
    ;;
  *)
    die "usage: scripts/development.sh start | stop | status"
    ;;
esac
