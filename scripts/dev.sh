#!/usr/bin/env bash
# Start, stop or inspect the local stack: Postgres, API, Worker and the web dev server.
#
#   scripts/dev.sh start    start everything and wait until each part answers
#   scripts/dev.sh stop     stop the API, Worker and web dev server (Postgres keeps running)
#   scripts/dev.sh status   show what is running
#
# Required environment:
#   ADMIN_KEY_HASH       SHA-256 hex (64 characters) of the admin secret. Never put the secret itself here.
# Optional environment:
#   ALLOWED_LOCAL_ROOT   folder that repositories may be registered from by local path
#                        (default: the parent folder of this repository)
#   API_PORT, WEB_PORT   default 5088 and 5173
#
# Runs under Git Bash on Windows. Process IDs are Windows IDs (from /proc/<pid>/winpid),
# so taskkill can stop the dotnet child processes.

set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
STATE="$ROOT/.dev"
API_PORT="${API_PORT:-5088}"
WEB_PORT="${WEB_PORT:-5173}"
API_URL="http://localhost:${API_PORT}"
WEB_URL="http://localhost:${WEB_PORT}"

mkdir -p "$STATE"

# Local settings (git-ignored): $STATE/env with lines like KEY=value (no quotes needed, Windows paths allowed).
# Read line by line, not with `source`, so backslashes in D:\work stay as written.
# A variable already set in the shell wins over the file.
load_env_file() {
  local file="$1" line key value
  [[ -f "$file" ]] || return 0
  while IFS= read -r line || [[ -n "$line" ]]; do
    line="${line%$'\r'}"
    [[ "$line" =~ ^[[:space:]]*(#|$) ]] && continue
    key="${line%%=*}"
    value="${line#*=}"
    key="${key//[[:space:]]/}"
    [[ "$key" =~ ^[A-Za-z_][A-Za-z0-9_]*$ ]] || continue
    [[ -n "${!key+x}" ]] && continue
    export "$key=$value"
  done <"$file"
}
load_env_file "$STATE/env"

log() { printf '%s\n' "$*"; }
die() { printf 'error: %s\n' "$*" >&2; exit 1; }

winpid_of() { cat "$STATE/$1.pid" 2>/dev/null || true; }

is_running() {
  local pid
  pid="$(winpid_of "$1")"
  [[ -n "$pid" ]] && tasklist //FI "PID eq $pid" 2>/dev/null | grep -q "$pid"
}

# Starts a command in the background, logs to $STATE/<name>.log and records its Windows process ID.
launch() {
  local name="$1" dir="$2" logfile="$STATE/$1.log"
  shift 2
  (cd "$dir"; nohup "$@" >"$logfile" 2>&1 & echo $! >"$STATE/$name.msys-pid")
  local msys
  msys="$(cat "$STATE/$name.msys-pid")"
  rm -f "$STATE/$name.msys-pid"
  for _ in $(seq 1 50); do
    [[ -e "/proc/$msys/winpid" ]] && break
    sleep 0.2
  done
  [[ -e "/proc/$msys/winpid" ]] || die "$name did not start; see $logfile"
  cat "/proc/$msys/winpid" >"$STATE/$name.pid"
}

stop_one() {
  local name="$1" pid
  pid="$(winpid_of "$name")"
  if [[ -z "$pid" ]]; then
    log "$name: not started by this script"
    return
  fi
  if is_running "$name"; then
    taskkill //PID "$pid" //T //F >/dev/null 2>&1 || true
    log "$name: stopped (pid $pid)"
  else
    log "$name: already stopped"
  fi
  rm -f "$STATE/$name.pid"
}

wait_for_url() {
  local url="$1" label="$2" logname="$3" seconds="$4"
  for _ in $(seq 1 "$seconds"); do
    if curl -fsS -o /dev/null --max-time 2 "$url"; then
      log "$label ready: $url"
      return 0
    fi
    sleep 1
  done
  die "$label did not answer at $url within ${seconds}s; see $STATE/$logname.log"
}

cmd_start() {
  [[ -n "${ADMIN_KEY_HASH:-}" ]] || die "set ADMIN_KEY_HASH to the SHA-256 hex of the admin secret"
  [[ "${#ADMIN_KEY_HASH}" -eq 64 ]] || die "ADMIN_KEY_HASH must be 64 hexadecimal characters"
  for name in api worker web; do
    is_running "$name" && die "$name is already running; run scripts/dev.sh stop first"
  done

  local allowed_root
  allowed_root="${ALLOWED_LOCAL_ROOT:-$(cygpath -w "$(dirname "$ROOT")")}"

  command -v docker >/dev/null || die "docker is not on PATH"
  command -v dotnet >/dev/null || die "dotnet is not on PATH"
  command -v npm >/dev/null || die "npm is not on PATH"

  log "Starting Postgres..."
  (cd "$ROOT" && docker compose up -d --wait postgres) || die "Postgres did not become healthy"

  if [[ ! -d "$ROOT/tools/web/node_modules" ]]; then
    log "Installing web dependencies (npm ci)..."
    (cd "$ROOT/tools/web" && npm ci)
  fi

  log "Starting API (migrations run on startup)..."
  (
    export DOTNET_ENVIRONMENT=Development
    export ASPNETCORE_URLS="$API_URL"
    export Auth__AdminKeyHash="$ADMIN_KEY_HASH"
    export Registration__AllowedLocalRoots__0="$allowed_root"
    launch api "$ROOT" dotnet run --project src/CodebaseIntelligence.Api --no-launch-profile
  )
  wait_for_url "$API_URL/health" "API" api 180

  log "Starting Worker..."
  (
    export DOTNET_ENVIRONMENT=Development
    export TypeScriptAnalyzer__ToolDirectory="$ROOT/tools/typescript-analyzer"
    launch worker "$ROOT" dotnet run --project src/CodebaseIntelligence.Worker --no-launch-profile
  )
  sleep 5
  is_running worker || die "Worker exited; see $STATE/worker.log"

  log "Starting web dev server..."
  launch web "$ROOT/tools/web" npm run dev -- --port "$WEB_PORT" --strictPort
  wait_for_url "$WEB_URL/" "Web" web 60

  log ""
  log "Stack is up:"
  log "  UI       $WEB_URL"
  log "  API      $API_URL  (health: $API_URL/health)"
  log "  Logs     $STATE/*.log"
  log "  Stop     scripts/dev.sh stop"
}

cmd_stop() {
  stop_one web
  stop_one worker
  stop_one api
}

cmd_status() {
  for name in api worker web; do
    if is_running "$name"; then
      log "$name: running (pid $(winpid_of "$name"))"
    else
      log "$name: stopped"
    fi
  done
  if curl -fsS -o /dev/null --max-time 2 "$API_URL/health"; then
    log "API health: OK"
  else
    log "API health: not answering"
  fi
}

case "${1:-}" in
  start) cmd_start ;;
  stop) cmd_stop ;;
  status) cmd_status ;;
  *) die "usage: scripts/dev.sh start|stop|status" ;;
esac
