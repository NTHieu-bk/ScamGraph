# API Reference — ScamGraph V4 (`/api/v1`)

All endpoints emit camelCase JSON, UTC ISO-8601 timestamps, and RFC 9457 / 7807 `application/problem+json` error payloads (`title`, `status`, `detail`, `code`, `traceId`).

## Authentication, Isolation, Limits & CSRF
- `POST /api/v1/demo/workspaces` mints an isolated workspace (`workspaces`) and issues two cookies:
  - `sg_session` (`HttpOnly`, `SameSite=Lax`, `Secure` when HTTPS / `Security__RequireSecureCookies=true`): opaque session credential mapped via SHA-256 hash.
  - `sg_csrf` (readable by same-origin JS, `SameSite=Lax`): CSRF token that must be echoed in the `X-CSRF-Token` header on all mutating (`POST`/`PATCH`/`PUT`/`DELETE`) requests.
- **Demo Role Simulation Notice:** `POST /api/v1/demo/role` switches between `reporter` and `analyst` inside the caller's isolated demo workspace for evaluation convenience; it is **not** production employee authentication.
- **Request Body Limit:** Kestrel enforces `MaxRequestBodySize = 65536` (`64 KB`); oversized bodies fail before model binding.
- Every database query filters by the server-resolved `WorkspaceId`; client-supplied cross-workspace UUIDs return `404 Not Found`.

## Endpoints

| Method | Path | Role | Description |
|---|---|---|---|
| `GET` | `/api/v1/health/live` | Public | Liveness probe (`200 OK`). |
| `GET` | `/api/v1/health/ready` | Public | Readiness probe (`200 OK` only when DB connects, `AI:Mode != mock` outside `Testing`, and `AI:ApiKey` + `Security:EntityHmacSecret` are configured; otherwise `503`). |
| `POST` | `/api/v1/demo/workspaces` | Public (IP rate-limited) | Creates isolated demo workspace (`Reporter` initial role) + sets session/CSRF cookies (`201 Created`). |
| `GET` | `/api/v1/session` | Reporter / Analyst | Returns workspace display ID, generation, role, AI mode, expiry, and CSRF token. |
| `POST` | `/api/v1/demo/role` | Demo Session | Rotates session token to `reporter` or `analyst` while preserving `ReporterSubjectId` in the same workspace. |
| `POST` | `/api/v1/demo/reset` | Analyst | Requires `{ "confirm": true }`; revokes current workspace, purges demo data, increments generation, and mints fresh cookies without clearing global AI daily budget. |
| `POST` | `/api/v1/reports` | Reporter / Analyst | Validates & redacts text (`1..4000` chars, rejects OTP/PAN secrets with `422`), honors `Idempotency-Key` header (`201 Created` or `200 OK`). |
| `POST` | `/api/v1/reports/{id}/analyze` | Owner / Analyst | Runs structured extraction, quote grounding, embedding, active Pattern Card retrieval, candidate HMAC evidence linking, and RAG assessment. |
| `GET` | `/api/v1/reports` | Reporter / Analyst | Paginated list (`pageSize <= 50`). Reporters see only their own reports; Analysts see workspace reports. |
| `GET` | `/api/v1/reports/{id}` | Owner / Analyst | Role-scoped detail DTO (Reporter response omits internal IDs and source report provenance). |
| `GET` | `/api/v1/reports/{id}/similar` | Analyst | Top-K behavioral similarity matches (reports & active Pattern Cards) via cosine similarity. |
| `GET` | `/api/v1/reports/{id}/evidence` | Analyst | Exact workspace-HMAC `shared_identifier` candidate links + interactive graph nodes/edges. |
| `POST` | `/api/v1/evidence/{id}/review` | Analyst | Accepts or rejects an evidence link with mandatory audit `reason` (`>= 5` chars). |
| `POST` | `/api/v1/patterns/drafts` | Analyst | Proposes a new `draft` Pattern Card v1 from `1..10` analyzed workspace reports (`201 Created`). |
| `GET` | `/api/v1/patterns` | Analyst | Lists Pattern Cards filtered by `status` (`active`, `draft`, `revoked`) and `search`. |
| `GET` | `/api/v1/patterns/{id}` | Analyst | Full Pattern Card detail, version history, source references, and audit trail. |
| `PATCH` | `/api/v1/patterns/{id}/versions/{vid}` | Analyst | Updates a `draft` version using optimistic concurrency `revisionToken` (`409` on mismatch). |
| `POST` | `/api/v1/patterns/{id}/versions/{vid}/approve` | Analyst | Embeds descriptor before DB transaction, supersedes previous active version, activates new version, and records audit event. |
| `POST` | `/api/v1/patterns/{id}/versions/{vid}/reject` | Analyst | Marks `draft` as `rejected` without altering any existing active version. |
| `POST` | `/api/v1/patterns/{id}/revisions` | Analyst | Clones active card + new source reports into a new `draft` version (`vN+1`). |
| `POST` | `/api/v1/patterns/{id}/revoke` | Analyst | Immediately revokes active Pattern Card (`activeVersionId = null`) while preserving historical report citation snapshots. |

## Standard ProblemDetails Error Codes (`application/problem+json`)

| HTTP Status | Representative `code` Values | Meaning |
|---|---|---|
| `401 Unauthorized` | `MISSING_SESSION`, `SESSION_NOT_FOUND`, `SESSION_EXPIRED` | Missing, revoked, or expired `sg_session` cookie (UI auto-bootstraps a fresh isolated workspace). |
| `403 Forbidden` | `CSRF_INVALID`, `FORBIDDEN_ROLE` | Missing/mismatched `X-CSRF-Token` or Reporter calling an Analyst-only endpoint. |
| `404 Not Found` | `REPORT_NOT_FOUND`, `PATTERN_NOT_FOUND`, `VERSION_NOT_FOUND`, `EVIDENCE_NOT_FOUND`, `WORKSPACE_NOT_FOUND` | Entity absent or belongs to a different workspace. |
| `409 Conflict` | `ANALYSIS_IN_FLIGHT`, `REVISION_CONFLICT`, `CONCURRENT_VERSION_STATE_CHANGE`, `VERSION_NOT_DRAFT`, `WORKSPACE_GENERATION_CHANGED` | Concurrent in-flight analysis, stale `revisionToken`, concurrent draft transition, or workspace reset occurred during inference. |
| `422 Unprocessable Entity` | `PROHIBITED_SENSITIVE_SECRET`, `INVALID_REPORT_LENGTH`, `REVIEW_REASON_REQUIRED`, `REVIEW_CONFIRMATION_REQUIRED`, `AI_SAFETY_REFUSAL`, `AI_CONTENT_FILTERED`, `AI_BOGUS_CITATION_REJECTED` | Input validation failure, sensitive OTP/card pattern blocked, missing analyst audit confirmation/reason, model safety refusal, or ungrounded citation rejected. |
| `429 Too Many Requests` | `WORKSPACE_CREATE_RATE_LIMITED`, `DAILY_REPORT_LIMIT_EXCEEDED`, `ANALYSIS_RATE_LIMITED`, `GLOBAL_DAILY_BUDGET_EXCEEDED`, `CONCURRENT_INFERENCE_LIMIT` | Per-IP workspace cap, workspace report/analysis quota, DB-persisted global daily AI cap, or single-instance concurrency slot limit reached (rejected prior to provider call). |
| `503 Service Unavailable` | `AI_UNAVAILABLE`, `AI_PROVIDER_TIMEOUT`, `AI_TRUNCATED_OUTPUT`, `AI_MALFORMED_JSON`, `AI_INVALID_SCHEMA`, `AI_EMBEDDING_DIMENSION_MISMATCH`, `AI_EMBEDDING_NON_FINITE`, `AI_EMBEDDING_ZERO_NORM` | Upstream AI provider timeout/error or strict contract/vector validation failure (persists `failed` status for explicit retry; never converted into `no_clear_indicators`). |
