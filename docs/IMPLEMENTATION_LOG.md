# Implementation Log (`IMPLEMENTATION_LOG.md`)

Chronological engineering log recording actual commands executed, build/test outcomes, files created/modified, root-cause fixes, and verified limitations per `IMPLEMENT.md` §0.

## Session 1 — 2026-11-27

### 1. G0 Environment Baseline & Stop-Gate Check
- **Workspace:** `c:\Users\ngoth\OneDrive\Máy tính\Web\Momo_Talent` (initially empty).
- **Verified Toolchains:**
  - `.NET SDK`: `10.0.400`
  - `Node.js`: `v25.8.1`, `npm`: `11.11.0`
  - `Docker`: `29.6.2` (`Docker Desktop.exe` installed, but `//./pipe/dockerDesktopLinuxEngine` is inactive on this Windows host).
  - `Git`: `2.55.0.windows.5`
- **Live AI Credential Check:**
  - `OPENAI_API_KEY`, `GEMINI_API_KEY`, `ANTHROPIC_API_KEY`, `AI__ApiKey`: all unset (`False`).
  - **Action taken per G0 & G4 Stop Gates:**
    1. Implemented full `OpenAiProviderClient` (`POST /v1/chat/completions` with `json_schema` `strict: true` and `POST /v1/embeddings` with bounded byte limit & single `Retry-After` retry) as the default `AI__Mode=live` adapter.
    2. Refused `AI__Mode=mock` outside `Development`/`Testing` and configured `/api/v1/health/ready` to return `503` when live AI or HMAC secrets are absent.
    3. Implemented primary `Npgsql` + `pgvector` persistence (`UseNpgsql(..., x => x.UseVector())`, `docker-compose.yml` with `pgvector/pgvector:pg17`) alongside the documented Stop Gate G4 `SqliteFallback` + exact cosine similarity contingency so automated integration and browser E2E tests execute deterministically on this machine.

### 2. Backend & Persistence Implementation (G1 – G3)
- **Files Created:**
  - `ScamGraph.sln`, `src/ScamGraph.Api/ScamGraph.Api.csproj`, `src/ScamGraph.Api/Program.cs`, `src/ScamGraph.Api/appsettings.json`
  - `src/ScamGraph.Api/Infrastructure/Configuration/ScamGraphOptions.cs`
  - `src/ScamGraph.Api/Infrastructure/Persistence/Entities.cs` (13 tenant-scoped tables: `workspaces`, `demo_sessions`, `reports`, `analyses`, `report_vectors`, `entities`, `evidence_links`, `pattern_cards`, `pattern_versions`, `pattern_sources`, `pattern_vectors`, `analysis_pattern_refs`, `audit_events`)
  - `src/ScamGraph.Api/Infrastructure/Persistence/ScamGraphDbContext.cs`
  - `src/ScamGraph.Api/Infrastructure/Security/RedactionAndEntityService.cs`
  - `src/ScamGraph.Api/Infrastructure/Security/SecurityContextAndMiddleware.cs`
  - `src/ScamGraph.Api/Infrastructure/Ai/AiInterfaces.cs`
  - `src/ScamGraph.Api/Infrastructure/Ai/OpenAiProviderClient.cs`
  - `src/ScamGraph.Api/Infrastructure/Ai/DeterministicMockAiServices.cs`
  - `src/ScamGraph.Api/Infrastructure/Ai/VectorSearchService.cs`
  - `src/ScamGraph.Api/Contracts/ApiContracts.cs`
  - `src/ScamGraph.Api/Features/Workspaces/WorkspaceDemoService.cs`
  - `src/ScamGraph.Api/Features/Reports/ReportAnalysisWorkflowService.cs`
  - `src/ScamGraph.Api/Features/Evidence/SimilarityAndEvidenceService.cs`
  - `src/ScamGraph.Api/Features/Patterns/PatternLifecycleService.cs`

### 3. Frontend Implementation (Three Screens + Evidence Graph)
- **Files Created:**
  - `src/scamgraph-web/package.json`, `tsconfig.json`, `vite.config.ts`, `playwright.config.ts`, `index.html`
  - `src/scamgraph-web/src/api/types.ts`, `src/scamgraph-web/src/api/client.ts`
  - `src/scamgraph-web/src/theme.ts`, `src/scamgraph-web/src/index.css`
  - `src/scamgraph-web/src/context/SessionContext.tsx`
  - `src/scamgraph-web/src/components/AppLayout.tsx`, `StatusBadges.tsx`, `EvidenceGraphSvg.tsx`
  - `src/scamgraph-web/src/pages/ReportIntakePage.tsx`, `InvestigationPage.tsx`, `PatternsPage.tsx`
  - `src/scamgraph-web/src/App.tsx`, `src/scamgraph-web/src/main.tsx`

### 4. Evaluation Dataset & Runner (G4)
- **Files Created:**
  - `evaluation/data/synthetic_reports_100.jsonl` (100 synthetic abstract Vietnamese reports: 5 categories × 15 + 25 benign/hard negatives; split `support=30`, `validation=25`, `test=45`)
  - `evaluation/data/support_pattern_cards.json` (5 support Pattern Cards derived strictly from `support` split)
  - `evaluation/data/demo_refund_fixtures.json` (separate demo fixtures, excluded from the 100-item count)
  - `evaluation/data/manifest.json` (SHA-256 split and file integrity hashes)
  - `evaluation/runner/ScamGraph.EvalRunner.csproj`, `evaluation/runner/Program.cs`

### 5. Iterative Failure-Directed Fixes Recorded During Verification
1. **Hostname-Local Regex Lookahead (`RedactionAndEntityService.cs`):** Unit test `Redaction_Masks_Pii_While_Preserving_Synthetic_Demo_Tokens` caught `(?!.*\.invalid\b)` skipping `user@gmail.com` when a `.invalid` domain appeared later on the same line. Fixed with hostname-local negative lookahead `(?![A-Za-z0-9.-]*\.invalid\b)`.
2. **Minimal API Test Configuration Resolution (`Program.cs`):** Deferred `IConfiguration` / `IOptions<AiOptions>` resolution inside `AddDbContext((sp, opts) => ...)` and scoped AI factories so `WebApplicationFactory<Program>.ConfigureAppConfiguration` overrides apply cleanly.
3. **SQLite `DateTimeOffset` Translation (`ScamGraphDbContext.cs`):** Added `DateTimeOffsetToBinaryConverter` when running under `SqliteFallback` while keeping native `timestamptz` on PostgreSQL.
4. **Workspace Reset Child-to-Parent Deletion (`WorkspaceDemoService.cs`):** Replaced tracked `RemoveRange` cascade double-delete with ordered `ExecuteDeleteAsync` SQL statements to eliminate `DbUpdateConcurrencyException` (`409`) when resetting workspaces containing linked `PatternSources`.
5. **Frontend Session Bootstrap Race (`ReportIntakePage.tsx`):** Playwright E2E caught a fast-click race where clicking submit during the initial ~80ms `POST /api/v1/demo/workspaces` bootstrap sent an unauthenticated `POST /api/v1/reports` (`401`). Fixed by disabling the submit button until `session && !sessionLoading`.

### 6. Final Verification Commands & Outputs
- `dotnet build ScamGraph.sln --no-restore -m:1 -nr:false` -> `0 Error(s)`
- `dotnet test ScamGraph.sln --no-build` -> `ScamGraph.UnitTests: Passed 7/7`, `ScamGraph.IntegrationTests: Passed 5/5` (`T01`–`T21`)
- `dotnet ScamGraph.EvalRunner.dll --baseline A --split test` -> `F1=0.8254 | FPR=0.4667 | EvPairPrec=1.0000` (written to `evaluation/results/run-20261127-162040-a-test/`)
- `dotnet ScamGraph.EvalRunner.dll --baseline B --split test` -> Exit code `2` (`BLOCKED: Baselines B/C/D require a real AI__ApiKey when AI__Mode=live`)
- `npm --prefix src/scamgraph-web run test` -> `Vitest: 3 passed (3)`
- `npm --prefix src/scamgraph-web run build` -> `Vite production bundle built cleanly`
- `npx playwright test` (against live local `ScamGraph.Api` serving `wwwroot` on `127.0.0.1:5095`, Headless Microsoft Edge, `AI__Mode=mock`) -> `1 passed (12.4s)` (`T22` intake -> investigation -> draft -> approve -> unseen variant RAG citation -> benign hard negative -> workspace reset `Gen 2`)

---

## Session 2 — 2026-11-27T17:06Z..17:45Z UTC (`AUDIT_AND_FIX.md` Remediation)

### 1. `FIX-00` — Contract Verification, Git Baseline & Docker Ignore
- **Timestamp (UTC):** `2026-11-27T17:07:00Z`
- **Environment:** Windows 10/11, `.NET SDK 10.0.400`, `Node v25.8.1`, `npm 11.11.0`, `Git 2.55.0.windows.5`.
- **Commands & Observed Outputs:**
  - `Get-FileHash IMPLEMENT.md,AUDIT_AND_FIX.md -Algorithm SHA256` -> Verified owner-restored 386-line `IMPLEMENT.md` (`709EC48151194D79829BFCCC618FB81E18DE7D3D64686535F8B950A9B40799A2`, Sections 0–16) and `AUDIT_AND_FIX.md` (`C46F432349F285FFD15F2DBA0EED10056BAD4111CD3C2B3F4E832297CA11935A`).
  - Checked `src/scamgraph-web/package-lock.json` -> Present and synced.
  - Checked `AI__ApiKey` / `OPENAI_API_KEY` -> Unset (`False`). Checked `docker info` -> `ERROR: error during connect: open //./pipe/dockerDesktopLinuxEngine: The system cannot find the file specified`.
  - Initialized local Git repository capturing untouched pre-remediation working tree (`bdbb657`), then added `.dockerignore` and untracked `tsconfig.tsbuildinfo` (`a8fd8a8`).

### 2. `FIX-01` — OpenAI Adapter Contract Hardening & Ambiguous Quote Grounding (`d0dd9b3`)
- **Changes:**
  - `src/ScamGraph.Api/Infrastructure/Ai/OpenAiProviderClient.cs`: Added `finish_reason` checks (`length` -> `503 AI_TRUNCATED_OUTPUT`; `content_filter` -> `422 AI_CONTENT_FILTERED`), explicit JSON property/type/length schema checks prior to deserialization (`AI_INVALID_SCHEMA`, `AI_MALFORMED_JSON`), embedding finite & non-zero L2 norm validation (`AI_EMBEDDING_NON_FINITE`, `AI_EMBEDDING_ZERO_NORM`), and immediate caller `CancellationToken` propagation without retry.
  - `src/ScamGraph.Api/Infrastructure/Security/RedactionAndEntityService.cs`: Updated `ResolveUniqueQuoteSpan` to reject duplicate substring occurrences (`secondIdx >= 0 -> null`) so ambiguous offsets are never emitted as grounded evidence.
  - Added `tests/ScamGraph.UnitTests/AiAdapterContractTests.cs` (`7` fake-HTTP contract test methods covering `R02`).

### 3. `FIX-02` — PostgreSQL EF Core Migration & Vector Search Parity (`e24225b`)
- **Changes:**
  - Added `GlobalQuotaCounterEntity` (`global_quota_counters`) to `Entities.cs` and `ScamGraphDbContext.cs`.
  - Added `DesignTimeScamGraphDbContextFactory.cs` and generated official EF Core PostgreSQL + `pgvector` migration `20261127173236_InitialPostgresSchema.cs` (`PostgresExtension:vector`, composite foreign keys, partial unique indexes).
  - Updated `VectorSearchService.cs` to filter `Dimension == queryVector.Length` and apply deterministic tie-breaking (`CreatedAt DESC, Id ASC`).
  - Added `tests/ScamGraph.UnitTests/VectorSearchParityTests.cs` (`2/2 PASS`) and `tests/ScamGraph.IntegrationTests/PostgresRealDbTests.cs` (opt-in real PostgreSQL verification via `TEST_POSTGRES_CONNECTION`).

### 4. `FIX-05` & `FIX-06` — Unified DB-Persisted Quota, Canary Privacy & Barrier Concurrency (`0699b5b`)
- **Root-Cause Fixes:**
  1. Fixed confirmed audit finding in `PatternLifecycleService.ApproveDraftAsync`: added `CheckAndReserveBillableOperationAsync` + `AcquireInferenceSlotAsync` prior to `embeddingService.EmbedAsync`.
  2. Replaced process-volatile daily budget counter with atomic SQL conditional updates on `global_quota_counters`, surviving both `POST /api/v1/demo/reset` and process restarts.
  3. Added `SanitizeAuditReason`, Kestrel `MaxRequestBodySize = 65536` (`64 KB`), loopback-only `ForwardedHeaders`, PostgreSQL `MigrateAsync()` vs ephemeral SQLite `EnsureCreatedAsync()`, and stricter `/api/v1/health/ready` secret/budget checks.
  4. Added transactional `WorkspaceGeneration` rechecks across all AI workflows (`R11`), single retrieval+assessment rerun when a retrieved Pattern Card is revoked/superseded mid-assessment (`R12`), and immediate `CancellationToken.None` cleanup (`ANALYSIS_CANCELLED`) on caller cancellation (`R13`).
  5. Added `tests/ScamGraph.IntegrationTests/QuotaPrivacyAndConcurrencyTests.cs` (`4` deterministic `TaskCompletionSource` barrier suites covering `R06`, `R08`, `R09`, `R10`, `R11`, `R12`, `R13`).

### 5. `FIX-03` — Fair Evaluation Ablation, Metric Separation & Hard Challenge Set v2 (`b701807` + manifest split update)
- **Changes:**
  - Extracted `evaluation/runner/EvaluationCore.cs` (`DatasetIntegrityValidator` + `EvaluationMetricsCalculator`) and updated `evaluation/runner/Program.cs` (`--live-smoke`, `--dataset v1|v2`, `--ai-mode live|mock_smoke`, paired `D_NO_CARDS`/`D` shared extraction+embedding stage, separate `Decided*` / `AbstainRate` / `ErrorRate` + `AllSamplePessimisticF1` / `AllSampleWorstCaseF1`, full-denominator `PatternRecall@5`, and separate `results.jsonl`, `metrics.json`, `summary.md`, `run_manifest.json`, `frozen_config.json` files).
  - Preserved `v1` and `run-20261127-162040-a-test` untouched; added `evaluation/data/challenge_hard_v2.jsonl` (`30` records), `support_pattern_cards_v2.json`, `manifest_v2.json`, `CHANGELOG.md`, and `tests/ScamGraph.UnitTests/EvaluationMetricsAndIntegrityTests.cs` (`R14`, `R15`).

### 6. `FIX-08` & `FIX-09` — UX Clarity, Session Expiry Recovery, Playwright E2E & Audit Deliverables (`e38af51` + final docs commit)
- **Commands & Observed Outputs (UTC `2026-11-27T17:35Z..17:44Z`):**
  - `dotnet build ScamGraph.sln --no-restore -m:1 -nr:false` -> `Build succeeded. 0 Warning(s), 0 Error(s)`
  - `dotnet test ScamGraph.sln --no-build` -> `ScamGraph.UnitTests: Passed 19/19`, `ScamGraph.IntegrationTests: Passed 10/10`
  - `npm --prefix src/scamgraph-web run test` -> `Vitest: 3 passed (3)`
  - `npm --prefix src/scamgraph-web run build` -> `vite v6.4.1 building for production... built in 21.06s`
  - `npx playwright test` (via `run_e2e.ps1` against `ScamGraph.Api` on `127.0.0.1:5095`, Headless Microsoft Edge, including `375x812` mobile overflow check and `401` cookie-clear auto-recovery) -> `HealthReady={"status":"ready"}`, `SPA_Fallback_Status=200`, `1 passed (5.7s)` (`PASS_MOCK`; caught and fixed a strict-mode multi-element match on `/Chưa rõ dấu hiệu lừa đảo/` with `.first()`).
  - `"C:\Program Files\Docker\Docker\resources\cli-plugins\docker-compose.exe" -f docker-compose.yml config --quiet` -> `ComposeDirectExit=0` (`PASS`).
  - `dotnet evaluation/runner/bin/Debug/net10.0/ScamGraph.EvalRunner.dll --dataset v2 --baseline A --split test` -> `[A] Coverage=1.0000 | DecidedF1=0.2500 | PessF1=0.2500 | DecidedFPR=0.2500 | PatRecall@5=N/A | EvPairF1=1.0000` (`evaluation/results/run-20261127-174329-v2-a-test-live/`).
  - `dotnet evaluation/runner/bin/Debug/net10.0/ScamGraph.EvalRunner.dll --dataset v2 --baseline ALL --split validation --ai-mode mock_smoke` -> Pipeline parity verified (`evaluation/results/run-20261127-174331-v2-all-validation-MOCK-SMOKE/`).
  - `dotnet evaluation/runner/bin/Debug/net10.0/ScamGraph.EvalRunner.dll --live-smoke` -> Exit code `2` (`BLOCKED: --live-smoke requires a real AI__ApiKey`).
