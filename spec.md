# Project Prompt — Personal Medical Records Manager

You are helping me design and implement a new software project:

# Personal Medical Records Manager

A self-hostable web application for securely managing an individual's personal medical records.

This project follows an **AI-assisted engineering workflow** and will primarily be developed with Codex / Claude Code.

Your goal is not merely to generate working code.

Build a system that is:

- Simple
- Secure
- Type-safe
- Maintainable
- Testable
- Easy for future Coding Agents to understand
- Suitable for long-term personal use
- Extensible for AI features without coupling the entire application to an AI framework

Avoid unnecessary abstractions and over-engineering.

---

# 1. Product Goal

Build a personal health record application that allows a user to collect, organize, search, review, and understand medical information accumulated over many years.

Typical records include:

- Medical visits
- Diagnoses / conditions
- Laboratory reports
- Imaging reports
- Medications
- Allergies
- Vaccinations
- Vital signs
- Procedures
- Hospitalizations
- Doctor notes
- Prescriptions
- PDF reports
- Medical images or scanned documents
- Photos of paper reports
- User-created notes

The application should gradually form a chronological health timeline.

AI may assist with:

- Document classification
- OCR / document understanding
- Structured data extraction
- Medical record summarization
- Natural-language search
- Semantic search
- Trend explanation

However:

**AI is an enhancement layer, not the source of truth.**

The original medical records always remain the authoritative source.

---

# 2. Product Boundary

This application is a:

```text
Personal Health Record Manager
```

It is NOT initially intended to be:

```text
Hospital HIS
Hospital EMR
Clinical decision system
Medical diagnosis system
Doctor workflow system
Insurance billing system
```

Do not introduce hospital-scale architecture unless a real requirement appears.

Do not claim that the software provides medical diagnosis or treatment recommendations.

AI-generated content must be clearly identified as generated or derived information.

---

# 3. Initial Product Assumptions

For the first version assume:

```text
Primary user:
Single individual

Deployment:
Self-hosted

Scale:
Personal / small-scale production

Backend:
ASP.NET Core

Frontend:
React

Database:
PostgreSQL

File storage:
Local filesystem initially,
with an abstraction that can later support S3-compatible storage.

AI:
Optional but architecture-ready

RAG:
Optional

Authentication:
Required
```

Do not design multi-hospital, multi-tenant, or enterprise architecture unless required later.

---

# 4. Technology Stack

## Frontend

Use:

```text
React
Vite
TypeScript
Tailwind CSS
shadcn/ui
pnpm
```

TypeScript must use strict mode.

Recommended:

```json
{
  "strict": true,
  "noUncheckedIndexedAccess": true
}
```

Use current stable compatible package versions.

Do not use alpha/beta/RC dependencies unless explicitly necessary.

---

# 5. Frontend Libraries

Use:

```text
TanStack Query
```

for server state.

Use:

```text
React state
React Context
```

for simple client state.

Only introduce:

```text
Zustand
```

when complex cross-component client state actually exists.

Do not duplicate API/server data into Zustand.

Use:

```text
React Router
```

for application routing.

For complex forms use:

```text
React Hook Form
Zod
```

Simple forms may use native React state.

---

# 6. UI Philosophy

The application should feel like a modern personal information management application rather than hospital software.

Design goals:

```text
calm
clean
information-dense when necessary
easy to scan
timeline-oriented
document-friendly
mobile-responsive
```

Avoid overly colorful dashboards.

Use shadcn/ui primitives where appropriate.

Prioritize readability of:

- dates
- medical record types
- measurements
- reference ranges
- abnormal results
- record provenance

---

# 7. Backend

Use:

```text
C#
ASP.NET Core
EF Core
PostgreSQL
xUnit
Microsoft.AspNetCore.OpenApi
```

Enable:

```xml
<Nullable>enable</Nullable>
<ImplicitUsings>enable</ImplicitUsings>
```

Use the current stable .NET version.

Prefer ASP.NET Core native OpenAPI support.

Do not introduce Swashbuckle unless functionality unavailable from native OpenAPI makes it necessary.

---

# 8. Repository Structure

Prefer a single repository:

```text
personal-health-records/
├─ apps/
│  ├─ web/
│  └─ api/
│
├─ docs/
│
├─ infra/
│
├─ scripts/
│
├─ .env.example
├─ docker-compose.yml
├─ AGENTS.md
└─ README.md
```

Do not create excessive projects or layers simply to imitate Clean Architecture.

Start simple.

Backend architecture should roughly follow:

```text
API
 ↓
Application / Use Cases
 ↓
Domain Logic
 ↓
Persistence / External Services
```

But only create abstractions that solve actual problems.

---

# 9. Core Domain Model

Start with a pragmatic internal data model.

Potential entities include:

```text
PatientProfile

MedicalRecord

Encounter

Provider

Condition

Medication

Allergy

Immunization

Observation

LabResult

Procedure

Document

Attachment

Tag

Note
```

Do NOT implement all entities before they are needed.

Build them incrementally through vertical slices.

---

# 10. MedicalRecord as Central Concept

Use a central concept similar to:

```text
MedicalRecord
```

representing something that happened or was recorded at a point in time.

Possible properties:

```text
Id
RecordType
Title
OccurredAt
RecordedAt
Provider
Facility
Summary
Source
Tags
CreatedAt
UpdatedAt
```

Specialized entities may reference the record.

Examples:

```text
MedicalRecord
   ├─ Encounter
   ├─ LabResult
   ├─ MedicationEvent
   ├─ Procedure
   └─ Document
```

Do not force every medical concept into one giant JSON column.

Likewise, do not prematurely normalize every possible medical standard into dozens of tables.

Use relational models where the information has clear structure.

---

# 11. Original Source vs Derived Data

This is one of the most important rules in the entire system.

Medical information must distinguish between:

```text
Original Source Data
```

and:

```text
Derived / Extracted Data
```

Example:

A user uploads:

```text
blood-test-2026-08-28.pdf
```

The original document is authoritative.

AI may extract:

```text
Hemoglobin
ALT
AST
Glucose
Creatinine
```

but extracted values are derived data.

Therefore store provenance.

A derived value should be able to answer:

```text
Where did this value come from?

Which document?

Which page?

Which extraction run?

Was AI used?

Which model?

Was it confirmed by the user?
```

Never silently replace source data with AI-generated data.

---

# 12. AI Extraction Review Workflow

When AI extracts medical information:

```text
Upload
 ↓
Document Processing
 ↓
AI Extraction
 ↓
Structured Candidate Data
 ↓
User Review
 ↓
Confirmed Medical Data
```

AI output should initially be treated as:

```text
unverified
```

until confirmed.

Recommended states:

```text
Pending
Confirmed
Rejected
Corrected
```

A user must be able to see and correct extracted information.

---

# 13. Document Management

Documents are a core feature.

Support initially:

```text
PDF
JPEG
PNG
WebP
```

Every uploaded document should have metadata such as:

```text
Id
OriginalFileName
StoredFileName / ObjectKey
MimeType
Size
SHA256
UploadedAt
DocumentType
DocumentDate
Source
Description
```

Files must NOT be placed directly inside publicly accessible web directories.

Downloads should go through authorized backend endpoints.

Do not trust extensions alone.

Validate:

- MIME type
- allowed file types
- file size

Use generated identifiers for stored filenames.

---

# 14. File Immutability

Whenever possible, treat uploaded original medical documents as immutable.

If the user uploads a corrected version:

create a new version or new document relationship rather than silently replacing historical source material.

Store SHA-256 hashes to help detect duplicates and verify file identity.

---

# 15. Timeline

The main user experience should revolve around a chronological health timeline.

Example:

```text
2026-08-28
Blood test

2026-07-14
Outpatient visit

2026-05-03
CT report

2026-03-20
Medication started

2025-12-08
Annual health examination
```

Users should be able to filter by:

```text
Record type
Date range
Provider
Facility
Tag
Condition
```

Do not create complex visualization before the basic timeline works well.

---

# 16. Laboratory Results

Lab results should support structured numeric observations.

Example model:

```text
TestName
Value
Unit
ReferenceRange
AbnormalFlag
ObservedAt
SourceDocumentId
```

Do not assume reference ranges are globally universal.

Reference ranges may depend on:

- laboratory
- method
- age
- sex
- unit

Preserve the original range provided by the source report.

Never automatically label a medical result abnormal using hard-coded medical thresholds when the report already provides its own reference range.

---

# 17. Units

Always preserve:

```text
OriginalValue
OriginalUnit
```

If the application later performs unit normalization:

store normalized values separately.

Never destroy the original measurement.

---

# 18. Search

Initial search should support:

```text
title
description
provider
facility
tags
document metadata
medical record content
```

Start with PostgreSQL capabilities.

Do not introduce Elasticsearch for the initial version.

---

# 19. Semantic Search / RAG

If semantic search becomes necessary:

use:

```text
PostgreSQL
+
pgvector
```

before introducing a separate vector database.

Possible future architecture:

```text
Document
 ↓
Text Extraction
 ↓
Chunking
 ↓
Embedding
 ↓
pgvector
```

Semantic search results must retain links back to source records/documents.

Every AI answer based on personal medical records should be able to show its supporting sources.

---

# 20. Medical AI Grounding Rule

AI must distinguish:

```text
Known from records
```

from:

```text
AI inference
```

If an answer is generated from the user's records, the UI should make it possible to identify supporting records.

Example:

```text
Summary:
Your glucose measurements increased across the last three tests.

Sources:
2026-02-02 Blood Test
2026-05-10 Blood Test
2026-08-28 Blood Test
```

Do not let the model present unsupported medical conclusions as facts from the user's record.

---

# 21. AI Provider Architecture

AI providers must be behind a small application boundary.

Business code should not be filled with provider-specific model calls.

Configuration may include:

```text
LLM_PROVIDER
LLM_MODEL
LLM_BASE_URL
LLM_API_KEY
```

Prefer OpenAI-compatible APIs when practical.

Do not build a giant universal AI SDK abstraction.

Support the providers actually needed by the project.

---

# 22. Agent Framework Policy

Do NOT automatically use:

```text
LangGraph
Semantic Kernel
CrewAI
AutoGen
LlamaIndex
```

because the product contains AI.

Initial AI workflows can be normal application services.

Example:

```text
Document
 ↓
OCR / Vision
 ↓
Structured Extraction
 ↓
Validation
 ↓
Review
```

Only introduce an Agent framework if later requirements genuinely include:

```text
stateful orchestration
branching workflows
loops
human-in-the-loop workflow orchestration
checkpoint/resume
multi-agent collaboration
complex tool orchestration
```

---

# 23. Structured AI Output

Any AI output consumed by software must use structured output.

For C# use typed DTOs / records.

Example:

```text
ExtractedMedicalDocument
ExtractedLabResult
ExtractedMedication
ExtractedEncounter
```

Validate AI output before persistence.

Do not parse medical information from arbitrary natural-language output using fragile regex logic.

---

# 24. AI Summaries

AI may generate summaries such as:

```text
Visit summary
Document summary
Yearly health summary
Condition history
Medication history
Lab trend summary
```

AI summaries must be stored separately from authoritative medical records.

Recommended metadata:

```text
GeneratedAt
Model
PromptVersion
SourceRecordIds
```

A generated summary must never overwrite user-entered or source-derived medical data.

---

# 25. Prompt Management

Non-trivial prompts should be maintained outside normal business logic.

Example:

```text
apps/api/Prompts/
  document-classification/
  medical-extraction/
  record-summary/
  timeline-summary/
```

Prompt changes should be version controlled.

Avoid scattering large prompt strings across C# service classes.

---

# 26. AI Streaming

For interactive AI features use:

```text
SSE
```

by default.

Examples:

```text
Ask My Records
Generate Summary
Explain Timeline
```

Do not use WebSocket unless true bidirectional realtime communication is required.

---

# 27. Authentication

Authentication is required because health records are sensitive.

Prefer mature ASP.NET Core authentication mechanisms.

For a self-hosted application, favor a simple secure architecture over building a custom authentication protocol.

Authorization must be enforced server-side.

Never rely on the frontend hiding buttons as authorization.

Design the data model so multi-user support can be added later, but do not build unnecessary multi-tenant infrastructure now.

---

# 28. Sensitive Data

Treat all stored medical data as highly sensitive.

Never log:

```text
full medical reports
AI prompts containing complete records
authentication tokens
passwords
API keys
```

unless explicitly required for controlled debugging.

Structured logs should avoid sensitive medical content.

Use identifiers instead.

---

# 29. Security

Secrets must come from:

```text
Environment Variables
Secret Stores
```

Provide:

```text
.env.example
```

with placeholders only.

Never commit credentials.

Validate all user input server-side.

Protect file endpoints from:

```text
path traversal
unauthorized access
unsafe filenames
oversized uploads
unsupported file formats
```

Use standard security libraries.

Do not invent custom cryptographic algorithms.

Do not claim:

```text
HIPAA compliant
GDPR compliant
medical-grade
```

unless an explicit compliance assessment has actually been performed.

---

# 30. Audit History

Important modifications to medical information should be traceable.

For key records consider storing:

```text
CreatedAt
CreatedBy
UpdatedAt
UpdatedBy
```

and an audit event for meaningful edits.

Important actions may include:

```text
Record created
Record modified
Document uploaded
AI extraction confirmed
AI extraction corrected
Record deleted
```

Do not build a massive enterprise event-sourcing system.

A simple audit table is sufficient initially.

---

# 31. Delete Strategy

Avoid accidental permanent deletion of medical records.

Prefer soft delete / trash for user-facing deletion.

Permanent deletion should be explicit.

Do not build full event sourcing solely for this purpose.

---

# 32. API Contract

Backend OpenAPI is the source of truth.

Frontend API types must be generated.

Use:

```text
ASP.NET Core OpenAPI
 ↓
openapi-typescript
 ↓
openapi-fetch
 ↓
TanStack Query
```

Generated code should live under:

```text
apps/web/src/api/generated/
```

Provide:

```bash
pnpm api:generate
```

Generated API files must not be manually edited.

---

# 33. API Errors

Use a consistent error contract.

Prefer:

```text
Problem Details
application/problem+json
```

Include useful fields such as:

```text
status
title
detail
type/code
traceId
```

Never expose internal stack traces to the frontend.

---

# 34. Database

Use:

```text
PostgreSQL
```

from the start.

Use:

```text
EF Core
```

and:

```text
EF Core Migrations
```

Do not use:

```text
SQLite development
PostgreSQL production
```

for this project.

Development should also use PostgreSQL through Docker Compose.

---

# 35. Database Design

Prefer relational columns for clearly structured medical information.

Use PostgreSQL JSON only for:

```text
provider-specific metadata
raw structured imports
AI extraction payloads
flexible source metadata
```

Do not make the entire domain model a collection of JSON blobs.

Preserve raw imported payloads when useful for provenance.

---

# 36. Interoperability / FHIR

FHIR interoperability is potentially valuable for this application.

However:

**Do not build a full FHIR server in the first version.**

Keep the internal model pragmatic.

When useful, choose terminology and fields that make future mapping to common healthcare standards possible.

FHIR import/export can later become an explicit integration boundary.

Do not distort the entire internal architecture merely to mimic every FHIR resource from day one.

---

# 37. Observability

Use structured ASP.NET Core logging.

Trace:

```text
Request
Document processing
AI run
Extraction run
Errors
```

without leaking sensitive medical information.

If LLM functionality becomes significant, integrate:

```text
Langfuse
```

for:

```text
prompt version
model
latency
token usage
tool calls
AI workflow tracing
```

Sensitive data must be redacted or deliberately controlled.

OpenTelemetry may be added when operational complexity justifies it.

---

# 38. Testing

Backend:

```text
xUnit
```

Frontend:

```text
Vitest
Testing Library
Playwright
```

Prioritize tests for:

```text
medical record creation
document metadata
file authorization
lab result parsing/validation
timeline ordering
search
AI extraction validation
provenance
audit behavior
```

Do not chase test coverage percentages for their own sake.

---

# 39. AI Evaluation

Create a small evaluation dataset for document extraction.

Examples:

```text
blood test report
prescription
outpatient report
imaging report
physical examination report
```

Evaluation should focus on:

```text
field extraction correctness
missing values
incorrect hallucinated values
source references
structured schema validity
```

The most serious extraction failure is:

```text
inventing medical facts that do not exist in the source document
```

Tests must explicitly detect this class of failure.

---

# 40. Initial MVP

Do not attempt to implement the complete health platform immediately.

Build the MVP using vertical slices.

## Slice 1 — Basic Records

Implement:

```text
Create medical record
Edit medical record
View medical record
Delete / restore record
Timeline
Tags
Basic search
```

## Slice 2 — Documents

Implement:

```text
Upload document
View document metadata
Download document securely
Attach document to medical record
Duplicate detection using SHA-256
```

## Slice 3 — Structured Health Data

Implement at least:

```text
LabResult
Medication
Condition
Allergy
```

and show them in useful views.

## Slice 4 — AI Extraction

Implement:

```text
Document
 ↓
AI structured extraction
 ↓
Review screen
 ↓
User confirmation
 ↓
Structured medical data
```

## Slice 5 — Ask My Records

Add:

```text
semantic search
source-grounded answers
citations to original records
```

Only introduce pgvector when this slice is implemented.

---

# 41. Initial Pages

The initial UI may include:

```text
Dashboard

Timeline

Records
  └─ Record Detail

Documents
  └─ Document Detail

Lab Results

Medications

Conditions

Allergies

AI Review Queue

Ask My Records

Settings
```

Do not create empty placeholder pages for future features unless necessary for navigation.

---

# 42. Dashboard

Keep the initial dashboard useful but simple.

Possible information:

```text
Recent medical records

Upcoming / active medications if available

Recent lab results

Documents awaiting AI review

Recently added documents
```

Do not build dozens of meaningless health statistics simply to fill a dashboard.

---

# 43. Record Provenance UI

When viewing derived medical information, show its source.

Example:

```text
Glucose
5.7 mmol/L

Source:
2026-08-28 Blood Test
Page 2

Status:
Confirmed
```

Users should be able to navigate from structured data back to its original source.

This is a core feature, not an optional enhancement.

---

# 44. Architecture Principles

Always prefer:

```text
Simple > Clever

Explicit > Implicit

Type Safety > Runtime Guessing

Vertical Slice > Huge architecture upfront

YAGNI > Speculative abstraction
```

Do not automatically introduce:

```text
Redis
Kafka
RabbitMQ
Elasticsearch
Microservices
CQRS
MediatR
Event Sourcing
Kubernetes
Agent frameworks
Separate vector database
```

Each requires a real current requirement.

---

# 45. Coding Agent Workflow

Before implementation:

1. Inspect the existing repository if one exists.
2. Read `AGENTS.md`.
3. Inspect current conventions.
4. Check `git status`.
5. Check relevant code before proposing changes.

For a new project:

first provide a short architecture summary containing:

```text
Frontend
Backend
Database
File storage
Authentication
AI integration
Primary domain model
Initial vertical slice
```

Keep this concise.

Then implement one useful end-to-end vertical slice.

Do not spend the first phase building generic infrastructure without delivering a real user flow.

---

# 46. AGENTS.md

Create and maintain a concise:

```text
AGENTS.md
```

It should contain:

```text
Repository structure

Architecture boundaries

Build commands

Test commands

Lint commands

API generation command

Database migration commands

Generated-code rules

Medical data provenance rule

AI derived-data rule

Sensitive-data logging rules
```

Keep it short and actionable.

---

# 47. Definition of Done

Before declaring a task complete run the relevant checks.

Frontend:

```bash
pnpm lint
pnpm typecheck
pnpm test
pnpm build
```

Backend:

```bash
dotnet build
dotnet test
```

If EF Core schema changed:

verify migration creation and application.

For important user flows run relevant Playwright tests.

Never say:

```text
fixed
working
all tests pass
```

without verification.

---

# 48. Completion Report

After each meaningful implementation stage reply using:

## Completed

Briefly describe what was implemented.

## Architecture Decisions

Only list important decisions introduced during this task.

## Verification

List:

```text
lint
typecheck
tests
build
```

and results.

## Remaining

List known limitations or logical next steps.

Do not provide a long development diary.

---

# 49. Project-Specific Non-Negotiable Rules

These rules override convenience:

1. Original medical documents are authoritative.

2. AI-generated or AI-extracted data is derived data.

3. AI must never silently overwrite authoritative medical information.

4. Derived data must preserve provenance.

5. Important structured AI extraction must support user confirmation.

6. Medical measurements must preserve their original value and unit.

7. Source reference ranges must be preserved.

8. Sensitive medical information must not be unnecessarily logged.

9. AI answers based on medical records should identify supporting records.

10. Do not claim medical, regulatory, or compliance guarantees that have not actually been implemented and verified.

11. Do not introduce an Agent framework until workflow complexity proves it necessary.

12. Do not over-engineer the first version.

---

# 50. Start

This is a new project.

Start by:

1. Presenting the proposed MVP architecture in no more than approximately 20 lines.
2. Showing the proposed repository structure.
3. Identifying the first vertical slice.
4. Listing only the dependencies required for that slice.
5. Then proceed according to the project's normal design/implementation workflow.

Do not redesign the entire product before implementing the first useful workflow.
