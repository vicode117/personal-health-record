#!/usr/bin/env bash
# Regenerates apps/web/src/api/generated/schema.d.ts from the running API's OpenAPI document.
# Usage: pnpm api:generate   (API must be running; override with PHR_API_URL)
set -euo pipefail

API_URL="${PHR_API_URL:-http://localhost:8080}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="$ROOT/apps/web/src/api/generated"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

if ! curl --noproxy '*' -fsS "$API_URL/openapi/v1.json" -o "$TMP/openapi.json"; then
  echo "error: could not fetch OpenAPI document from $API_URL/openapi/v1.json" >&2
  echo "start the API first: dotnet run --project apps/api" >&2
  exit 1
fi

mkdir -p "$OUT"
pnpm --dir "$ROOT/apps/web" exec openapi-typescript "$TMP/openapi.json" -o "$OUT/schema.d.ts"
echo "wrote $OUT/schema.d.ts"
