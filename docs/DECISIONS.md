# Architectural & Design Decisions (`DECISIONS.md`)

All design defaults, package selections, and operational trade-offs recorded per `IMPLEMENT.md` §0 and §16.

## ADR-001: Repository Root in `Momo_Talent/`
- **Date:** 2026-11-27
- **Context:** `IMPLEMENT.md` §5 illustrates `ScamGraph/` as the top-level directory, while the user explicitly instructed working inside `Momo_Talent/`.
- **Decision:** Use `Momo_Talent/` directly as the repository root containing `ScamGraph.sln`, `IMPLEMENT.md`, `Dockerfile`, `docker-compose.yml`, `src/`, `tests/`, `evaluation/`, and `docs/`.
- **Rationale:** Avoids redundant `Momo_Talent/ScamGraph/` nesting and keeps Docker/CI/Git commands directly rooted in `Momo_Talent`.

## ADR-002: Direct OpenAI REST Adapter via Typed `HttpClient`
- **Date:** 2026-11-27
- **Context:** `IMPLEMENT.md` §4 & §7 require structured JSON schema outputs (`strict: true`), embeddings (`text-embedding-3-small`, 1536 dims default), bounded response byte limits, single `Retry-After` retry on 429/5xx, cancellation, and token usage accounting without guessing preview SDK signatures.
- **Decision:** Implement `IAiProvider` (`IExtractionService`, `IEmbeddingService`, `IAssessmentService`, `IPatternDraftService`) over `IHttpClientFactory` targeting OpenAI's documented `POST /v1/chat/completions` (`response_format.type = "json_schema"`, `strict = true`) and `POST /v1/embeddings` APIs, with `AI__BaseUrl` configurable.
- **Rationale:** Zero third-party AI SDK version drift, deterministic JSON Schema enforcement, exact stream byte-cap enforcement (`AI__MaxResponseBytes=262144`), and clean `HttpMessageHandler` testability.

## ADR-003: Strict Separation of `AI__Mode=live` vs Test-Only `AI__Mode=mock`
- **Date:** 2026-11-27
- **Context:** At initial bootstrap (G0), no live `OPENAI_API_KEY` / `AI__ApiKey` is present in the local machine environment. `IMPLEMENT.md` §7.1 and §12 G0 forbid simulating live AI results or allowing mock mode in production readiness.
- **Decision:**
  1. Default configuration is `AI__Mode=live`.
  2. `/api/v1/health/ready` and startup validation in `Production` reject `AI__Mode=mock`, missing `AI__ApiKey`, missing `AI__ChatModel`, or missing `Security__EntityHmacSecret` with `503 Service Unavailable`.
  3. `DeterministicMockAiServices` is registered ONLY when `AI__Mode=mock` AND `ASPNETCORE_ENVIRONMENT` is `Testing` or `Development` (explicitly bannered in `/api/v1/session` so UI/testers never confuse test-mock with live AI).
  4. `evaluation/results/` ships without fabricated LLM benchmark scores; Baseline A (deterministic local rule-based) can run offline, while Baselines B/C/D require live `AI__ApiKey`.

## ADR-004: PostgreSQL + `pgvector` Exact Cosine Search Primary Persistence
- **Date:** 2026-11-27
- **Context:** `IMPLEMENT.md` §4 & §6 specify PostgreSQL + EF Core/Npgsql + `pgvector` with exact nearest-neighbor cosine distance (`1 - cosine_distance`), composite `(workspace_id, id)` tenant scoping, and documented exact in-memory/SQL cosine contingency only if a host lacks `pgvector`.
- **Decision:** Primary persistence uses `Npgsql.EntityFrameworkCore.PostgreSQL` + `Pgvector.EntityFrameworkCore` against `pgvector/pgvector:pg17` (configured in `docker-compose.yml` and integration tests). Exact vector search filters by `workspace_id`, `model`, `descriptor_version`, and active/latest flags prior to ordering by cosine distance, with no HNSW approximate index in MVP.

## ADR-005: Uncalibrated Design Defaults
- **Date:** 2026-11-27
- **Decision:** All numeric thresholds (`AI__MinimumSimilarity=0.65`, `AI__TopK=5`, `Demo__MaxReportLength=4000`, `Demo__MaxReportsPerDay=30`, `Demo__MaxAnalysesPer10Minutes=10`, `Demo__MaxConcurrentInferences=2`, `Demo__WorkspaceTtlHours=24`) are **unvalidated engineering defaults** per `IMPLEMENT.md` §0 and must be tuned only on the frozen validation split once live AI credentials are supplied.

## ADR-006: EF Core PostgreSQL Migrations vs Ephemeral SQLite Test Contingency (`FIX-02`)
- **Date:** 2026-11-28
- **Context:** `AUDIT_AND_FIX.md` §5 prohibits mixing `EnsureCreatedAsync()` and `MigrateAsync()` on PostgreSQL and requires reproducible EF Core Migrations for PostgreSQL + `pgvector`.
- **Decision:** Generated initial PostgreSQL migration `InitialPostgresSchema` (`Infrastructure/Persistence/Migrations/`). In `Program.cs`, `Database__Provider=Postgres` executes `db.Database.MigrateAsync()` exclusively, whereas `Database__Provider=SqliteFallback` uses `EnsureCreatedAsync()` strictly on isolated ephemeral local/test DB files. Real PostgreSQL integration tests live in `PostgresRealDbTests.cs` (`TEST_POSTGRES_CONNECTION`) and never silently claim `PASS` via SQLite.

## ADR-007: Unified Billable Quota Guard & DB-Persisted Global Daily Budget (`FIX-05`)
- **Date:** 2026-11-28
- **Context:** Audit confirmed `PatternLifecycleService.ApproveDraftAsync` called `EmbedAsync` without `QuotaAndConcurrencyGuard`, and in-memory daily counters reset on process restart.
- **Decision:** Added `global_quota_counters` table with atomic conditional SQL increment (`WHERE QuotaDay == today && RequestsUsed < GlobalDailyRequestLimit`) inside `CheckAndReserveBillableOperationAsync`. Every billable workflow (`AnalyzeReportAsync`, `CreateDraftAsync`, `CreateRevisionDraftAsync`, and `ApproveDraftAsync`) reserves quota and acquires the bounded concurrency slot *before* calling any AI provider method. Single-instance process semaphore limitation is documented transparently without adding Redis.

## ADR-008: Concurrency Rechecks, Mid-Assessment Revocation & Cancellation Cleanup (`FIX-06`)
- **Date:** 2026-11-28
- **Decision:**
  1. All long-running AI workflows (`AnalyzeReportAsync`, `CreateDraftAsync`, `ApproveDraftAsync`, `CreateRevisionDraftAsync`) capture `WorkspaceGeneration` prior to inference and re-verify active workspace + generation inside the commit transaction (`409 WORKSPACE_GENERATION_CHANGED`).
  2. If any retrieved Pattern Card version is revoked or superseded while `AssessAsync` is executing, `AnalyzeReportAsync` reruns vector retrieval + assessment once against the updated active set prior to commit.
  3. On `OperationCanceledException`, `AnalyzeReportAsync` immediately clears `InFlight = false` (`ANALYSIS_CANCELLED`) using `CancellationToken.None` so cancelled requests never leave orphaned in-flight locks, and commit checks `trackedAttempt.InFlight && AttemptNo == latestAttemptNo` so stale attempts never overwrite newer results.

## ADR-009: Fair Evaluation Ablation, Metric Separation & Challenge Dataset v2 (`FIX-03`)
- **Date:** 2026-11-28
- **Decision:**
  1. Preserved v1 (`synthetic_reports_100.jsonl`) and historical `run-20261127-162040-a-test` untouched; added independent `challenge_hard_v2.jsonl` (`30` records) removing direct label cues, adding short/ambiguous cases, and decoupling `groundTruthEvidencePeers` from `groundTruthCampaignPeers`.
  2. Standardized `D_NO_CARDS` and `D` on the identical extraction + descriptor + embedding pipeline, reusing shared `(ValidatedExtraction, Embedding)` in paired ablation runs so differences reflect strictly the presence/absence of approved Pattern Cards.
  3. Separated `Decided*` binary confusion metrics from `AbstainRate` (`insufficient_information`) and `ErrorRate` (`failed`), added `AllSamplePessimisticF1` / `AllSampleWorstCaseF1` bounds, included retrieval misses/errors in `PatternRecall@5` denominator, and gated `EstimatedCostPerReportUsd` on explicitly supplied pricing rates (`N/A` otherwise).

