#!/usr/bin/env bash
# Starts the full e2e stack (PostgreSQL + API + Vite dev server).
# The Vite dev server stays in the foreground so Playwright can manage its lifetime.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

# Load the developer's .env (AI credentials etc.) when present.
if [ -f .env ]; then
  set -a
  . ./.env
  set +a
fi

# Prefer a user-local .NET install (global.json pins SDK 10; system dotnet may be older).
export PATH="$HOME/.dotnet:$PATH"

docker compose up -d db >/dev/null

if ! curl --noproxy '*' -fsS http://localhost:8080/healthz >/dev/null 2>&1; then
  dotnet run --project apps/api > /tmp/phr-e2e-api.log 2>&1 &
  for _ in $(seq 1 60); do
    if curl --noproxy '*' -fsS http://localhost:8080/healthz >/dev/null 2>&1; then
      break
    fi
    sleep 2
  done
fi

# Bypass any system proxy for local requests made by the dev tooling.
export NO_PROXY="localhost,127.0.0.1"
export no_proxy="localhost,127.0.0.1"

exec pnpm --dir apps/web dev
