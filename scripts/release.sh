#!/usr/bin/env bash
# Runs the whole stack in Docker: Postgres, TEI, API, Worker and the web app.
#
#   scripts/release.sh up        build the images and start everything, then wait until the API answers
#   scripts/release.sh down      stop the stack (data volumes are kept)
#   scripts/release.sh status    show the containers
#   scripts/release.sh logs      follow the logs
#
# Settings come from .env in the repository root (copy .env.example and fill it in). It is git-ignored.
# Required: ADMIN_KEY_HASH, the SHA-256 hex (64 characters) of the admin secret.
#
# Development does not use this script. scripts/development.sh starts only Postgres and TEI, and the API,
# Worker and web app run on the host.

set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
API_URL="http://localhost:5088"
WEB_URL="http://localhost:5173"

log() { printf '%s\n' "$*"; }
die() { printf 'error: %s\n' "$*" >&2; exit 1; }

compose() { (cd "$ROOT" && docker compose --profile release "$@"); }

read_env_value() {
  local key="$1" line
  [[ -f "$ROOT/.env" ]] || return 0
  while IFS= read -r line || [[ -n "$line" ]]; do
    line="${line%$'\r'}"
    [[ "$line" =~ ^[[:space:]]*# ]] && continue
    if [[ "$line" == "$key="* ]]; then
      printf '%s' "${line#*=}"
      return 0
    fi
  done <"$ROOT/.env"
}

cmd_up() {
  command -v docker >/dev/null || die "docker is not on PATH"
  [[ -f "$ROOT/.env" ]] || die "create .env from .env.example first (it needs ADMIN_KEY_HASH)"

  local hash="${ADMIN_KEY_HASH:-$(read_env_value ADMIN_KEY_HASH)}"
  [[ -n "$hash" ]] || die "ADMIN_KEY_HASH is empty in .env"
  [[ "${#hash}" -eq 64 ]] || die "ADMIN_KEY_HASH must be 64 hexadecimal characters"
  export ADMIN_KEY_HASH="$hash"

  local postgres_password="${POSTGRES_PASSWORD:-$(read_env_value POSTGRES_PASSWORD)}"
  if [[ -n "$postgres_password" ]]; then
    export POSTGRES_PASSWORD="$postgres_password"
  fi

  log "Building images and starting the stack..."
  compose up -d --build || die "docker compose up failed"

  for _ in $(seq 1 180); do
    if curl -fsS -o /dev/null --max-time 2 "$API_URL/health"; then
      log "API ready: $API_URL"
      log "Web app:   $WEB_URL"
      return 0
    fi
    sleep 1
  done
  die "the API did not answer at $API_URL/health within 180s; see: scripts/release.sh logs"
}

cmd_down() {
  compose down
}

cmd_status() {
  compose ps
}

cmd_logs() {
  compose logs -f --tail 100
}

case "${1:-}" in
  up) cmd_up ;;
  down) cmd_down ;;
  status) cmd_status ;;
  logs) cmd_logs ;;
  *) die "usage: scripts/release.sh up|down|status|logs" ;;
esac
