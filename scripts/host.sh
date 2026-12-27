#!/usr/bin/env bash
# Runs the API, Worker and web app on this machine. Postgres and TEI run in Docker.
# Use it for repositories the Linux container can't analyze, such as .NET Framework or Windows-only projects.
#
#   scripts/host.sh up        start Postgres and TEI, then the API, Worker and web app on this machine
#   scripts/host.sh down      stop everything: the API, Worker, web app, Postgres and TEI (data is kept)
#   scripts/host.sh status    show what is running
#   scripts/host.sh logs      follow the logs in data/host/
#
# Build once before the first run, then the script only starts the apps:
#   dotnet build CodebaseIntelligence.slnx -p:UseArtifactsOutput=true
#
# Settings come from .env (git-ignored):
#   ADMIN_KEY_HASH       required, the same value as for scripts/docker.sh
#   LOCAL_REPO_ROOT      optional, the folder the API may register repositories from, e.g. D:\work\projects
#
# The release containers for the API, Worker and web app are stopped first, so only one of each runs.
# To run everything in Docker instead, use scripts/docker.sh.

set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
STATE_DIR="$ROOT/data/host"
API_URL="http://localhost:5088"
WEB_URL="http://localhost:5173"
APPS=(api worker web)

log() { printf '%s\n' "$*"; }
die() { printf 'error: %s\n' "$*" >&2; exit 1; }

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

# Windows process id of an MSYS process, which taskkill needs. Falls back to the MSYS pid.
windows_pid() {
  local winpid
  winpid="$(cat "/proc/$1/winpid" 2>/dev/null || true)"
  printf '%s' "${winpid:-$1}"
}

is_running() {
  local pid_file="$STATE_DIR/$1.pid"
  [[ -f "$pid_file" ]] && kill -0 "$(cat "$pid_file")" 2>/dev/null
}

start_app() {
  local name="$1"
  shift
  ( cd "$ROOT" && exec "$@" ) >"$STATE_DIR/$name.log" 2>&1 &
  echo $! >"$STATE_DIR/$name.pid"
}

stop_app() {
  local name="$1" pid_file="$STATE_DIR/$1.pid"
  [[ -f "$pid_file" ]] || return 0
  local pid
  pid="$(cat "$pid_file")"
  if kill -0 "$pid" 2>/dev/null; then
    # Stops the whole process tree: dotnet run starts a child process for the app itself.
    taskkill //PID "$(windows_pid "$pid")" //T //F >/dev/null 2>&1 || kill "$pid" 2>/dev/null || true
  fi
  rm -f "$pid_file"
  log "stopped $name"
}

cmd_up() {
  command -v docker >/dev/null || die "docker is not on PATH"
  command -v dotnet >/dev/null || die "dotnet is not on PATH"
  command -v npm >/dev/null || die "npm is not on PATH"
  [[ -f "$ROOT/.env" ]] || die "create .env from .env.example first (it needs ADMIN_KEY_HASH)"

  local hash="${ADMIN_KEY_HASH:-$(read_env_value ADMIN_KEY_HASH)}"
  [[ -n "$hash" ]] || die "ADMIN_KEY_HASH is empty in .env"
  [[ "${#hash}" -eq 64 ]] || die "ADMIN_KEY_HASH must be 64 hexadecimal characters"

  for app in "${APPS[@]}"; do
    is_running "$app" && die "$app is already running; run scripts/host.sh down first"
  done

  local analyzer_dir="$ROOT/tools/typescript-analyzer"
  [[ -f "$analyzer_dir/src/cli.js" ]] || die "run 'npm ci --prefix tools/typescript-analyzer' first"

  log "Stopping the release containers for the API, Worker and web app..."
  (cd "$ROOT" && docker compose --profile release stop api worker web) >/dev/null 2>&1 || true

  log "Starting Postgres and TEI in Docker..."
  (cd "$ROOT" && docker compose --profile tei up -d --wait postgres tei) || die "Postgres or TEI did not become healthy"

  # Same embedding settings as the release containers. A hashing Worker would overwrite bge vectors.
  local postgres_password="${POSTGRES_PASSWORD:-$(read_env_value POSTGRES_PASSWORD)}"
  export Database__ConnectionString="Host=localhost;Port=5432;Database=codebase_intelligence;Username=ci;Password=${postgres_password:-ci_dev_password}"
  export Auth__AdminKeyHash="$hash"
  export Embedding__Provider=tei
  export Embedding__Tei__BaseUrl=http://localhost:8080
  export Embedding__Tei__Model=BAAI/bge-small-en-v1.5
  export TypeScriptAnalyzer__ToolDirectory="$(cd "$analyzer_dir" && pwd -W 2>/dev/null || pwd)"
  local repo_root="${LOCAL_REPO_ROOT:-$(read_env_value LOCAL_REPO_ROOT)}"
  if [[ -n "$repo_root" ]]; then
    export Registration__AllowedLocalRoots__0="$repo_root"
  fi

  mkdir -p "$STATE_DIR"
  log "Starting the API, Worker and web app on this machine..."
  start_app api dotnet run --no-build --project src/CodebaseIntelligence.Api
  start_app worker dotnet run --no-build --project src/CodebaseIntelligence.Worker
  start_app web npm run dev --prefix tools/web

  for _ in $(seq 1 90); do
    if curl -fsS -o /dev/null --max-time 2 "$API_URL/health"; then
      log ""
      log "API:      $API_URL"
      log "Web app:  $WEB_URL"
      log "Logs:     scripts/host.sh logs"
      return 0
    fi
    sleep 1
  done
  die "the API did not answer at $API_URL/health within 90s; see data/host/api.log (did you run dotnet build first?)"
}

cmd_down() {
  for app in "${APPS[@]}"; do
    stop_app "$app"
  done
  log "Stopping Postgres and TEI (data is kept)..."
  (cd "$ROOT" && docker compose --profile tei stop postgres tei) || die "could not stop Postgres and TEI"
}

cmd_status() {
  for app in "${APPS[@]}"; do
    if is_running "$app"; then
      log "$app: running"
    else
      log "$app: not running"
    fi
  done
  if curl -fsS -o /dev/null --max-time 2 "$API_URL/health"; then
    log "API health: OK"
  else
    log "API health: not answering"
  fi
  (cd "$ROOT" && docker compose --profile tei ps postgres tei) || true
}

cmd_logs() {
  mkdir -p "$STATE_DIR"
  tail -n 100 -f "$STATE_DIR"/*.log
}

case "${1:-}" in
  up) cmd_up ;;
  down) cmd_down ;;
  status) cmd_status ;;
  logs) cmd_logs ;;
  *) die "usage: scripts/host.sh up|down|status|logs" ;;
esac
