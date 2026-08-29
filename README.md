# Personal Health Records

A self-hostable web application for managing one person's medical records: a chronological
health timeline, documents, structured health data, and optional AI assistance that is always
subordinate to the original records.

This is a **personal health record manager**. It is not a medical device, does not provide
diagnoses or treatment recommendations, and makes no compliance claims (HIPAA/GDPR/medical-grade).

## Features

- **Timeline** of medical records with tags, full-text search, and filters
- **Documents**: immutable uploads (PDF/images), SHA-256 duplicate detection, secure downloads
- **Health data**: lab results (original values/units/ranges preserved), medications, conditions, allergies
- **AI extraction** (optional): upload → AI proposes entries → human review queue → confirmed data
  with the source document attached as provenance. Off until `Ai__BaseUrl`/`Ai__ApiKey` are set.
- **Ask my records** (optional): pgvector semantic search over your confirmed data with
  streamed, source-cited answers (SSE)
- **Audit history** for every meaningful change; trash with restore before anything is purged

## Stack

- **Frontend:** React + Vite + TypeScript (strict) + Tailwind CSS + shadcn/ui, TanStack Query, React Router
- **Backend:** ASP.NET Core (.NET 10), EF Core, PostgreSQL, native OpenAPI
- **Database:** PostgreSQL 17 (Docker Compose, used for development and production alike)
- **Auth:** ASP.NET Core cookie authentication, single user configured via environment variables

## Quickstart

Prerequisites: .NET 10 SDK, Node 20+/pnpm, Docker.

```bash
cp .env.example .env          # adjust credentials
dotnet tool restore
docker compose up -d db       # start PostgreSQL

dotnet run --project apps/api     # API on http://localhost:8080 (migrates DB on startup)
pnpm install
pnpm --dir apps/web dev           # web on http://localhost:5173 (proxies /api to :8080)
```

Default development login: `admin` / `changeme` (override with `Auth__Username` / `Auth__Password`).
In production an explicit `Auth__Password` is required.

## Useful commands

| Task | Command |
| --- | --- |
| Backend build / tests | `dotnet build` · `dotnet test` |
| Frontend checks | `pnpm lint` · `pnpm typecheck` · `pnpm test` · `pnpm build` |
| E2E (browser) tests | `pnpm --dir apps/web exec playwright test` |
| Regenerate API client | `pnpm api:generate` (API must be running) |
| New EF migration | `dotnet ef migrations add <Name> --project apps/api -o Data/Migrations` |
| Extraction evaluation (spec §39) | `python3 scripts/extraction_eval.py` (API running with AI configured) |

## Connecting a real AI provider

Copy `.env.example` to `.env` and fill in an OpenAI-compatible provider:

```bash
Ai__BaseUrl=https://api.openai.com/v1     # or any OpenAI-compatible endpoint
Ai__ApiKey=sk-...
Ai__Model=gpt-4o-mini                     # vision-capable model recommended for scans
```

Then run the API with the file loaded (`set -a; source .env; set +a; dotnet run --project apps/api`).
Digital PDFs are processed with server-side text extraction; scanned pages and images use a
vision model. Run the small extraction evaluation set against your provider with
`python3 scripts/extraction_eval.py` (spec §39 — measures missing/incorrect/hallucinated fields).

## Production deployment

```bash
cp .env.example .env   # set PHR_DOMAIN, PHR_DB_PASSWORD, Auth__Password
docker compose -f compose.prod.yml up -d --build
```

One container serves the built SPA and API; Caddy fronts it with automatic HTTPS for
`PHR_DOMAIN` (use `PHR_DOMAIN=":80"` for plain local HTTP). Data lives in named volumes
(`phr_db_data`, `phr_filestore`).

## CI / releases

- `ci.yml` runs backend tests (Testcontainers), frontend checks and the Playwright e2e suite on every push/PR.
- `release.yml` runs on `v*` tags: self-contained binaries for Linux/macOS/Windows, a multi-arch
  Docker image on GHCR, and a GitHub release.
- `eval.yml` (manual) runs the extraction evaluation against a real provider when repository
  secrets `AI_BASE_URL` / `AI_API_KEY` are configured and the `AI_EVAL_ENABLED` variable is `true`.

## Documentation

- [docs/architecture.md](docs/architecture.md) — architecture, domain model, slice roadmap
- [AGENTS.md](AGENTS.md) — conventions and rules for coding agents
- [spec.md](spec.md) — the product spec this implementation follows
