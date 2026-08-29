# AGENTS.md

Guidance for coding agents working in this repository. Keep it short; change it when the repo changes.

## Repository structure

```text
apps/web/    React (Vite, TypeScript strict, Tailwind, shadcn/ui) SPA
apps/api/    ASP.NET Core (.NET) minimal API + EF Core + PostgreSQL
docs/        Architecture notes and roadmap
infra/       Deployment configuration (added when needed)
scripts/     Developer scripts
```

## Commands

| Task | Command |
| --- | --- |
| Start PostgreSQL | `docker compose up -d db` |
| Run API (port 8080) | `dotnet run --project apps/api` |
| Run web dev server (port 5173) | `pnpm --dir apps/web dev` |
| Backend build / tests | `dotnet build` / `dotnet test` |
| Frontend lint / typecheck / test / build | `pnpm lint` / `pnpm typecheck` / `pnpm test` / `pnpm build` (from repo root; delegate to `apps/web`) |
| E2E tests (Playwright) | `pnpm --dir apps/web exec playwright test` (starts its own stack; needs `NO_PROXY=localhost,127.0.0.1` behind a proxy) |
| Regenerate frontend API client | `pnpm api:generate` (requires API running on :8080) |
| Create EF migration | `dotnet ef migrations add <Name> --project apps/api -o Data/Migrations` |
| Apply migrations | automatic on API startup; manual: `dotnet ef database update --project apps/api` |

Run `dotnet tool restore` once to get `dotnet-ef`.

## Architecture boundaries

- Flow: API endpoints → application feature code → EF Core / PostgreSQL. No extra layers without a real need.
- Vertical slices per feature (e.g. `Features/Records`, `Features/Auth`); no MediatR/CQRS/event sourcing/agent frameworks unless a real requirement appears (spec §44).
- Frontend: server state only via TanStack Query over the generated API client; no server data in client stores.
- Generated code lives in `apps/web/src/api/generated/` — never hand-edit it; regenerate with `pnpm api:generate`.
- Backend OpenAPI (`/openapi/v1.json`) is the single source of truth for the API contract.

## Medical data rules (non-negotiable)

- Original medical documents are authoritative. AI-extracted data is derived data, stored separately, marked unverified until the user confirms it, and must never silently overwrite authoritative data.
- Any derived value must carry provenance: source document, page, extraction run, model, and user-confirmation state.
- Medical measurements preserve original value + unit; reference ranges come from the source report and are never replaced by hard-coded thresholds.

## Sensitive-data rules

- Never log medical content (titles, summaries, documents, AI prompts) or credentials/tokens. Log ids and action names only.
- Secrets come from environment variables only. `.env.example` holds placeholders; never commit real credentials.
- Never claim HIPAA/GDPR/medical-grade compliance, or diagnostic capability.

## Definition of Done

Before claiming any task complete: `dotnet build`, `dotnet test`, `pnpm lint`, `pnpm typecheck`, `pnpm test`, `pnpm build` all pass for the touched areas; if the EF model changed, a migration was created and applies cleanly.
