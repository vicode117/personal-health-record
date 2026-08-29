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
agent frameworks, separate vector DB. Semantic search will use PostgreSQL + pgvector if/when
Slice 5 is implemented.

## Slice roadmap

1. **Basic records** (this slice): CRUD, timeline, tags, search, trash, audit.
2. **Documents**: upload, metadata, secure download, attach to records, SHA-256 dedupe.
3. **Structured health data**: LabResult, Medication, Condition, Allergy views.
4. **AI extraction**: document → structured candidate → review screen → confirmed data.
5. **Ask My Records**: semantic search + source-grounded answers (pgvector).
