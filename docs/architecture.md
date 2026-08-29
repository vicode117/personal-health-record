# Architecture

## MVP architecture (Slice 1)

```text
Browser (React SPA, apps/web)
  │  openapi-fetch client generated from backend OpenAPI
  ▼
ASP.NET Core minimal API (apps/api)  — cookie auth, authorization on all record endpoints
  ▼
Feature slices (Features/Records, Features/Auth, Features/Audit)
  ▼
EF Core + PostgreSQL (Docker Compose)      File storage (Slice 2, IFileStorage abstraction)
                                           AI boundary (Slice 4, behind app-owned interface)
```

- Frontend: React 19 + Vite + TS strict + Tailwind + shadcn/ui primitives; TanStack Query for
  server state; React Router; React Hook Form + Zod for the record form; Vitest/Testing Library +
  Playwright for tests.
- Backend: .NET 10 minimal APIs, xUnit integration tests (WebApplicationFactory + Testcontainers
  PostgreSQL), native OpenAPI (`AddOpenApi`), ProblemDetails (`application/problem+json`) with traceId.
- Data model (Slice 1): `MedicalRecord` (central concept: type, title, occurred/recorded at,
  provider, facility, summary, source, tags, audit fields, soft delete) + `Tag` (m:n) +
  append-only `AuditEvent` + `AppUser` (single seeded user; multi-user-ready).
- Soft delete: records go to trash; restore or explicit purge only from trash.
- Provenance from day one: `RecordSource` on every record; audit events for created/updated/
  deleted/restored/purged. AI-derived data (later slices) will live in its own tables with
  confirmation state and never overwrite these fields.

## Deliberately excluded (spec §44)

Redis, Kafka/RabbitMQ, Elasticsearch, microservices, CQRS/MediatR, event sourcing, Kubernetes,
agent frameworks. Semantic search uses PostgreSQL + pgvector (no separate vector DB).

## AI architecture (Slices 4-5)

- One boundary: `IAiClient` (OpenAI-compatible chat + embeddings). Business code never touches
  a provider SDK; the whole feature stays disabled until `Ai__BaseUrl`/`Ai__ApiKey` are set.
- **Extraction**: document → vision/chat call with a versioned embedded prompt
  (`apps/api/Prompts/medical-extraction/system-v1.md`) → `ExtractionRun` + `ExtractionCandidate`
  rows (payload stored verbatim, raw response kept as text) → human review (confirm / correct /
  reject). Confirmed entries are created in the real tables with the source document attached
  as provenance; candidates are never authoritative data.
- **Ask my records**: `semantic_chunks` (pgvector `vector` column) built from confirmed data
  only; top-k cosine search grounds an SSE-streamed answer that cites its sources with links
  back to records and documents. Prompt + version + model recorded with every run.

## Slice status

1. **Basic records** ✅ 2. **Documents** ✅ 3. **Structured health data** ✅
4. **AI extraction** ✅ 5. **Ask my records** ✅ (all behind the same auth + audit model)
