# ScamGraph V5 — Implementation Log (`V5_IMPLEMENTATION_LOG.md`)

Nhật ký thực thi từng milestone theo đúng mẫu báo cáo trong [`IMPLEMENT_V5.md`](../IMPLEMENT_V5.md) §16.

---

## Milestone M0 — Repository Audit and Baseline Freeze
- **Status:** `PASS` (Offline baseline verified; awaiting owner sign-off for branch creation and M1/M2 kickoff)
- **Baseline commit / current commit:** `54f4a1c4a79b2a278110de2f55a9523a33d0a4e0` (branch `main`, uncommitted M0 specification & audit docs only)
- **Scope completed / explicitly deferred:**
  - Completed: Saved authoritative `IMPLEMENT_V5.md`; audited V4 backend/frontend/evaluation/persistence/security files; verified dataset manifests (`v1` 100 samples, `v2` 30 samples); installed `.NET SDK 10.0.404` on workstation; created untracked local `.env` with cryptographically random 32-byte `Security__EntityHmacSecret` (leaving `AI__ApiKey` blank); ran full offline backend/frontend restore, build, test, and `docker compose config -q`; authored `docs/V5_IMPLEMENTATION_PLAN.md`, `docs/V5_TEST_REPORT.md`, `docs/V5_RELEASE_CHECKLIST.md`, and `docs/V5_IMPLEMENTATION_LOG.md`.
  - Explicitly deferred: Git branch creation (`upgrade/scamgraph-v5`) awaiting owner workflow approval; all M1 live AI / real PostgreSQL / HTTPS deployment tasks pending credentials and hosting; zero product source code changes made in M0.
- **Existing contracts and invariants verified:**
  - Verified `/api/v1` minimal API endpoints, `MaxRequestBodySize = 65_536`, `ForwardedHeaders` loopback trust, `sg_session`/`sg_csrf`/`X-CSRF-Token`, `WorkspaceSessionContext`, `QuotaAndConcurrencyGuard`, `PatternLifecycleService.CreateDraftAsync` internal transaction boundary, `VectorSearchService` pgvector/SQLite parity, and `api/client.ts` JSON `Content-Type` header behavior (flagging `FormData` handling for M5).
  - Verified `.env` is ignored by Git (`git check-ignore .env` → `.env`).
- **Decisions and deviations from `IMPLEMENT_V5.md`:**
  - None (no product code changes). Noted line-ending SHA-256 delta on Windows checkout for `IMPLEMENT.md` (`7bc03449...` vs LF archive hash `709ec481...`) while Git commit SHA (`54f4a1c4...`) matches exactly.
- **Files added / modified / removed:**
  - Added: `IMPLEMENT_V5.md` (authoritative V5 specification)
  - Added: `docs/V5_IMPLEMENTATION_PLAN.md` (M0 delta audit, synchronized M0–M7 plan, API compatibility map)
  - Added: `docs/V5_TEST_REPORT.md` (M0 actual baseline results & V5 test matrix)
  - Added: `docs/V5_RELEASE_CHECKLIST.md` (G0–G7 gates & owner unblock checklist)
  - Added: `docs/V5_IMPLEMENTATION_LOG.md` (this log)
  - Added (untracked, `.gitignore`d): `.env` (populated with random `Security__EntityHmacSecret`; `AI__ApiKey` blank)
- **API/schema changes and compatibility assessment:** None in M0; 100% V4 compatibility preserved.
- **Commands executed (secrets redacted):**
  - `git rev-parse HEAD`, `git status -sb`, `git check-ignore .env`
  - `winget install --id Microsoft.DotNet.SDK.10 --exact --accept-package-agreements --accept-source-agreements --silent` (Exit `0`)
  - `dotnet --list-sdks && dotnet restore ScamGraph.sln && dotnet build ScamGraph.sln --no-restore -m:1 -nr:false && dotnet test ScamGraph.sln --no-build --logger "console;verbosity=normal"` (Exit `0`)
  - `npm --prefix src/scamgraph-web ci && npm --prefix src/scamgraph-web run test && npm --prefix src/scamgraph-web run build` (Exit `0`)
  - `docker compose config -q` (Exit `0`)
  - `docker info --format "{{.ServerVersion}}"` (Exit `1` — Docker Linux Engine not running/installed)
- **Actual test counts: passed / failed / skipped; environment; exit codes:**
  - `ScamGraph.UnitTests`: `19 passed / 0 failed / 0 skipped` (Offline `.NET 10.0.404`, Exit `0`) — `PASS`
  - `ScamGraph.IntegrationTests` (SQLite/Mock suites): `9 passed / 0 failed` (`SqliteFallback` + Mock/Fake Barrier AI, Exit `0`) — `PASS_MOCK`
  - `PostgresRealDbTests` (`1` test method): no-op without `TEST_POSTGRES_CONNECTION` — recorded as `BLOCKED` (NOT counted as `PASS`)
  - `src/scamgraph-web` Vitest: `3 passed / 0 failed / 0 skipped` (Node `v24.14.1`, Vitest `3.2.7`, Exit `0`) — `PASS`
  - `src/scamgraph-web` build (`tsc -b && vite build`): `0` errors (Exit `0`) — `PASS`
- **Live AI / real PG / public HTTPS evidence:** `BLOCKED` — `AI__ApiKey` unset, Docker Desktop Linux Engine unavailable (`//./pipe/dockerDesktopLinuxEngine` not found), no PostgreSQL `pgvector` connection or public HTTPS host configured yet.
- **Security/privacy/race checks and known limitations:**
  - Recorded 4 NuGet `NU1903` warnings on `SQLitePCLRaw.lib.e_sqlite3 2.1.10` (`GHSA-2m69-gcr7-jv3q`, test/contingency SQLite path) and 3 `npm audit` warnings (`1 moderate, 2 critical`).
  - Confirmed `.env` is ignored and no secrets were logged or committed.
- **Gate `G0` status + evidence paths:** `PASS` (offline baseline complete, awaiting owner sign-off) — [`IMPLEMENT_V5.md`](../IMPLEMENT_V5.md), [`docs/V5_IMPLEMENTATION_PLAN.md`](./V5_IMPLEMENTATION_PLAN.md), [`docs/V5_TEST_REPORT.md`](./V5_TEST_REPORT.md), [`docs/V5_RELEASE_CHECKLIST.md`](./V5_RELEASE_CHECKLIST.md).
- **Blockers and owner actions:**
  1. Populate `AI__ApiKey` privately in local `.env`.
  2. Provide PostgreSQL 17 + `pgvector` (install/start Docker Desktop or provide a disposable cloud PostgreSQL test DB connection string).
  3. Approve public HTTPS hosting provider for staging/contest release.
  4. Approve creating branch `upgrade/scamgraph-v5` and confirm next milestone (`M1` vs offline `M2` while waiting for infra).
- **Rollback strategy:** No source code or DB schema modified; rollback is removing untracked M0 docs if undesired.
- **Next milestone recommendation (do not execute yet):** Proceed to **M1 (V4 Live Foundation + Real PostgreSQL + V4 Live Benchmark + Staging HTTPS)** once owner supplies `AI__ApiKey` and PostgreSQL `pgvector`; or, if infra is temporarily pending, request explicit owner approval to implement **M2 (ScamGraph Protect text-first)** offline with feature flag `Features__ProtectEnabled`.

---

## Milestone M1.0 — Git Checkpoint
- **Status:** `PASS`
- **Baseline commit / current commit:** `54f4a1c4` (`main` V4) → `7e708a5` (M0 docs committed on `main` by owner) → branch `upgrade/scamgraph-v5` created at `7e708a5`
- **Scope completed:** Created `upgrade/scamgraph-v5` without modifying `main`, reset, or force push; verified `7e708a5` contains only the 5 M0/V5 docs (`IMPLEMENT_V5.md`, `docs/V5_*.md`) and `.env` is excluded by `.gitignore`.
- **Commands executed:** `git switch -c upgrade/scamgraph-v5`, `git log -n 3 --stat --oneline`, `git status -sb`.
- **Blockers:** None.

---

## Milestone M1.1 (Part 1 — Hardening & Test Gate) — Docker & Real PostgreSQL Foundation
- **Status:** `BLOCKED` (Code/config prep complete at `8614ec7`; execution against real PostgreSQL 17 + `pgvector` blocked pending manual Docker Desktop GUI start)
- **Baseline commit / current commit:** `7e708a5` → `8614ec7` (`upgrade/scamgraph-v5`)
- **Scope completed / explicitly deferred:**
  - Completed:
    - Verified Windows environment: `VirtualizationFirmwareEnabled = True`, WSL 2 default version `2` (`Ubuntu` and `docker-desktop` distros present, currently `Stopped`), Docker Desktop `4.99.0` installed at `%LOCALAPPDATA%\Programs\DockerDesktop\Docker Desktop.exe`.
    - Restricted PostgreSQL local port binding in `docker-compose.yml` from `5432:5432` to `127.0.0.1:5432:5432`.
    - Added `POSTGRES_PASSWORD=CHANGE_ME_STRONG_LOCAL_PASSWORD` placeholder to `.env.example` and generated a unique 24-char strong password in local untracked `.env`.
    - Implemented `[PostgresFact]` test gate in `tests/ScamGraph.IntegrationTests/PostgresRealDbTests.cs`: skips explicitly with `BLOCKED` message when `TEST_POSTGRES_CONNECTION` is unset (never falsely reports `PASS`), and fails hard (`Assert.Fail`, exit `1`) when `REQUIRE_POSTGRES_TESTS=true`.
    - Added `M1_1_RealPostgres_Full_Workflow_Isolation_Quota_Reset_Lifecycle_And_Concurrency` covering migration, `pg_extension = vector`, `pgvector` cosine parity, workspace isolation, CSRF/role checks, pattern draft→approve→RAG→revoke lifecycle, concurrent approve race, reset cleanup, and persistent `global_quota_counters` across restart on disposable per-test PostgreSQL databases.
  - Explicitly deferred (blocked): Starting `pgvector/pgvector:pg17` container and executing `PostgresRealDbTests` against live PostgreSQL.
- **Files modified:**
  - `docker-compose.yml` (loopback port binding `127.0.0.1:5432:5432`)
  - `.env.example` (`POSTGRES_PASSWORD` placeholder)
  - `tests/ScamGraph.IntegrationTests/PostgresRealDbTests.cs` (`[PostgresFact]` gate + real PG workflow suite)
  - Untracked `.env` (unique local `POSTGRES_PASSWORD` populated; `AI__ApiKey` still blank)
- **Commands executed & results:**
  - `docker compose config -q` → Exit `0` (`PASS`)
  - `dotnet test tests/ScamGraph.IntegrationTests --no-build --filter "FullyQualifiedName~PostgresRealDbTests"` (unset env) → Exit `0`, `Total: 2, Skipped: 2` (explicit `BLOCKED` skip)
  - `$env:REQUIRE_POSTGRES_TESTS='true'; dotnet test ... --filter "FullyQualifiedName~R04_R05"` (unset env) → Exit `1`, `Failed: 1` (strict gate verified)
  - `docker info` → Exit `1` (`open //./pipe/dockerDesktopLinuxEngine: The system cannot find the file specified`); `Docker Desktop.exe` did not persist when launched from non-interactive shell session.
- **Blockers and owner actions:**
  1. Launch **Docker Desktop** manually from Windows Start Menu / system tray and wait until **Engine running** (Linux/WSL2 engine active).
  2. Once Docker Desktop is running, confirm so agent can execute `docker compose up -d postgres` and `REQUIRE_POSTGRES_TESTS=true` + `TEST_POSTGRES_CONNECTION=...` full PostgreSQL test run.

---

## Milestone M1.2 — Dependency Security Audit
- **Status:** `PASS`
- **Baseline commit / current commit:** `8614ec7` → `385e314` (`upgrade/scamgraph-v5`)
- **Audit findings:**
  1. **Backend NuGet (`dotnet list ScamGraph.sln package --vulnerable --include-transitive`):**
     - Found: `SQLitePCLRaw.lib.e_sqlite3` `2.1.10` (`High`, `GHSA-2m69-gcr7-jv3q`), transitive via `Microsoft.EntityFrameworkCore.Sqlite 9.0.4` across all 4 projects (`ScamGraph.Api`, `ScamGraph.UnitTests`, `ScamGraph.IntegrationTests`, `ScamGraph.EvalRunner`).
     - Exposure: Only executed in `SqliteFallback` local dev/test contingency; not used when `Database__Provider=Postgres` in staging/production, but packaged in API output.
     - Resolution: Pinned compatible patch `SQLitePCLRaw.lib.e_sqlite3` `2.1.14` in `src/ScamGraph.Api/ScamGraph.Api.csproj` (commit `385e314`). Re-audit confirmed **0 vulnerable packages** across all 4 projects and `dotnet build` dropped from `4 Warning(s)` to **`0 Warning(s), 0 Error(s)`**.
  2. **Frontend Production Dependencies (`npm --prefix src/scamgraph-web audit --omit=dev`):**
     - Result: **`found 0 vulnerabilities`**. Zero runtime/production bundle exposure.
  3. **Frontend Dev Dependencies (`npm --prefix src/scamgraph-web audit`):**
     - Found 3 dev-only advisories under `vitest@3.2.7`:
       - `@vitest/mocker <=4.1.11` (`moderate`: `GHSA-82fw-gwwq-j7x9`, `GHSA-qxg6-89mg-rqv8`)
       - `tinypool <=2.1.1` (`critical`: `GHSA-5gmw-xhrv-c9v3`, `GHSA-85c8-ppgw-ccpr`)
     - Exposure: Strictly `devDependencies` (local/CI Vitest test runner only; never bundled into `dist/` or copied into runtime Docker image).
     - Resolution decision: Per M1.2 policy (no `npm audit fix --force`, no breaking major-version jump to `vitest@5.1.2`), accepted as documented dev-only risk with zero staging/production runtime impact; re-evaluate upgrade path post-contest or in dedicated Vite/Vitest major upgrade.
- **Files modified:** `src/ScamGraph.Api/ScamGraph.Api.csproj` (added `SQLitePCLRaw.lib.e_sqlite3 2.1.14`).
- **Regression tests after fix:**
  - `dotnet list ScamGraph.sln package --vulnerable --include-transitive` → Exit `0`, **0 vulnerable packages**
  - `dotnet build ScamGraph.sln --no-restore -m:1 -nr:false` → Exit `0`, **`0 Warning(s), 0 Error(s)`**
  - `ScamGraph.UnitTests` → Exit `0`, `19 passed, 0 failed, 0 skipped` (`PASS`)
  - `ScamGraph.IntegrationTests` → Exit `0`, `9 passed (SQLite/Mock), 0 failed, 2 skipped (PostgresRealDbTests BLOCKED)` (`PASS_MOCK` + honest `BLOCKED` gate)
  - `npm --prefix src/scamgraph-web run test` → Exit `0`, `3 passed` (`PASS`)
  - `npm --prefix src/scamgraph-web run build` → Exit `0`, `0` TS errors (`PASS`)
- **Rollback strategy:** `git revert 385e314` restores transitive resolution of `SQLitePCLRaw.lib.e_sqlite3 2.1.10`.

---

## Milestone M1.1 (Part 2 — Completed) — Real PostgreSQL 17 + `pgvector` Verification
- **Status:** `PASS` (Real PostgreSQL 17.12 + `pgvector 0.8.7` verified; 2 real V4 concurrency/ordering bugs caught and fixed in `2b2ebcd`)
- **Baseline commit / current commit:** `f47734f` → `2b2ebcd` (`upgrade/scamgraph-v5`)
- **Environment verified:**
  - Docker Client `29.9.3` / Server `29.9.3` (`linux`), `scamgraph-postgres` (`pgvector/pgvector:pg17`) healthy, bound strictly to `127.0.0.1:5432->5432/tcp`.
  - Verified `PostgreSQL 17.12` and `pg_available_extensions` `vector=0.8.7`.
- **Root-cause bugs caught by real PostgreSQL tests & fixed (`2b2ebcd`):**
  1. `PatternLifecycleService.ApproveDraftAsync`: concurrent `approve` requests on PostgreSQL `READ COMMITTED` raced on `INSERT INTO pattern_vectors` (`23505 PK_pattern_vectors`) and returned `500` instead of `409`. Fixed by acquiring row lock (`SELECT * FROM pattern_cards ... FOR UPDATE`) on PostgreSQL inside the short commit transaction (after `EmbedAsync` completes) + mapping unique constraint conflicts (`23505` / SQLite `19`) to `409 CONCURRENT_VERSION_STATE_CHANGE`.
  2. `PatternLifecycleService.ApproveDraftAsync`: approving `v2` to supersede `v1` could fail with filtered unique index violation `(WorkspaceId, PatternId) WHERE State='approved'` due to EF Core batch statement ordering. Fixed by flushing `prevApproved` (`State = Superseded`) via `SaveChangesAsync` inside the same atomic transaction before setting `version.State = Approved`.
- **Commands executed & actual test counts:**
  - `docker compose up -d postgres && docker compose ps postgres` → Exit `0` (`healthy`, `127.0.0.1:5432->5432/tcp`)
  - `dotnet build ScamGraph.sln --no-restore -m:1 -nr:false` → Exit `0` (`0 Warning(s), 0 Error(s)`)
  - `REQUIRE_POSTGRES_TESTS=true` + `TEST_POSTGRES_CONNECTION` (disposable per-test DBs) `dotnet test ScamGraph.sln --no-build` → Exit `0`:
    - `ScamGraph.UnitTests`: `19 passed, 0 failed, 0 skipped` (`PASS`)
    - `ScamGraph.IntegrationTests`: `11 passed, 0 failed, 0 skipped` (includes `9` SQLite/Mock suites + **both** real PostgreSQL 17 + `pgvector` suites `R04_R05` and `M1_1` — `0` skipped!)

---

## Milestone M1.3 & M1.4 (Partial — Blocked on OpenAI Account Credits)
- **Status:** `BLOCKED` (`HTTP 429 insufficient_quota / credit_balance_exhausted` from OpenAI API; Docker live stack & fail-closed provider failure handling verified `PASS`)
- **Docker live stack verification (`PASS`):**
  - Multi-stage `Dockerfile` built cleanly (`node:22-alpine` Vite bundle + `.NET 10` Release publish + `aspnet:10.0` runtime, image `scamgraph-api:latest`).
  - Made host API port configurable in `docker-compose.yml` (`127.0.0.1:${API_PORT:-8080}:8080`) because host port `8080` is occupied by an unrelated container (`web-frontend-server`) on this workstation; started `scamgraph-api` on `127.0.0.1:8088->8080/tcp`.
  - Confirmed startup migration `20261127173236_InitialPostgresSchema` applied cleanly to PostgreSQL `scamgraph`.
  - Confirmed `GET /api/v1/health/live` → `200 OK`, `GET /api/v1/health/ready` → `200 OK` (`{"status":"ready"}`), `GET /` SPA → `200 OK`.
  - Confirmed live session reports `aiMode: "live"` (no fallback to mock).
  - Verified **provider failure handling** live: `POST /api/v1/reports/{id}/analyze` returned `HTTP 503` (`code: "AI_UPSTREAM_429"`) and persisted `status: "failed"`, `errorCode: "AI_UPSTREAM_429"`, `assessment: null` (never fabricated a safe result).
- **Live OpenAI diagnostic (`BLOCKED`):**
  - `ScamGraph.EvalRunner --live-smoke` → Exit `1` (`HTTP 429` from OpenAI).
  - Direct error-code check (without printing key) confirmed: `OPENAI_HTTP=429 type=insufficient_quota code=credit_balance_exhausted` ("You have no credits remaining. Add credits to continue using the API at https://platform.openai.com/settings/organization/billing/.").
- **M1.4 Cost Estimate Prepared (Awaiting Credits + Owner Approval):**
  - Formula from `evaluation/runner/Program.cs` (`--baseline ALL` with paired `D_NO_CARDS`/`D` caching): Chat calls = $S + 7N$, Embedding calls = $S + K + 2N$.
  - `v2 validation` pilot ($S=10, K=4, N=8$): `66` chat + `30` embed = `96` calls (~`~\$0.021`).
  - Full M1.4 (`v2 val` + `v2 test` + `v1 val` + `v1 test`) + M1.3 smoke/E2E: ~`728` chat + `286` embed = `1,014` calls (~`~\$0.23` estimated at `gpt-4o-mini` \$0.15/\$0.60 per 1M & `text-embedding-3-small` \$0.02 per 1M; conservative 2× buffer ~`\$0.50`).
- **Security Hygiene Verified:**
  - `.env` is ignored by Git (`git check-ignore .env` → `.env`); Git history scan (`git log --all -p` for `sk-proj-`) → `False` (`0` exposures); `.env.example` restored to placeholders only (`EXAMPLE_CLEAN=True`).
- **Blocker & Owner Action Required:**
  - Add billing credits to OpenAI API account (or supply a funded OpenAI/compatible API key in `.env`), then confirm to re-run `--live-smoke`, full M1.3 live E2E, and M1.4 `v2 validation` pilot before full benchmark approval.

---

## Milestone M1.3 (Completed) — Live AI Foundation via Google AI Studio (Gemini Free Tier)
- **Status:** `PASS_LIVE`
- **Provider / Models Verified:** `Provider=Gemini` (`https://generativelanguage.googleapis.com/v1beta/openai`), `ChatModel=gemini-3.5-flash-lite`, `EmbeddingModel=gemini-embedding-001` (`EmbeddingDimension=1536`), `AI__Mode=live` (0đ on Google AI Studio Free Tier; zero code changes required in `OpenAiProviderClient`).
- **Live Smoke Evidence (`evaluation/results/live-smoke-20261128-063814.json`):** Exit `0`, `PASS_LIVE` across all 5 live operations:
  - `extract`: `gemini-3.5-flash-lite`, `1853 ms`, `217/166` tokens, `groundedIndicators=1`
  - `report_embed`: `gemini-embedding-001`, `441 ms`, `dimension=1536`, `l2Norm=0.701467`
  - `pattern_draft`: `gemini-3.5-flash-lite`, `1927 ms`, `723/367` tokens
  - `approval_embed`: `gemini-embedding-001`, `612 ms`, `dimension=1536`
  - `rag_assess`: `gemini-3.5-flash-lite`, `2204 ms`, `2030/455` tokens, `riskLevel=suspicious`, `citedCount=1`
- **Full Live E2E Workflow on Docker Stack (`127.0.0.1:8088`, PostgreSQL `17.12` + `pgvector 0.8.7` + Live Gemini):**
  - `GET /api/v1/health/live` = `200`, `GET /api/v1/health/ready` = `200`, `session.aiMode = "live"`.
  - Unseen electric-bill refund scam (`R1`, `R2` sharing `DEMO_ACCOUNT_M13_LIVE_01`): `risk=suspicious`, `kb=no_match`, `quotes=2` grounded, `llmModel=gemini-3.5-flash-lite`, `embeddingModel=gemini-embedding-001`.
  - `GET /reports/{r2}/similar`: `1` match (`similarity=0.725` via `pgvector`).
  - `GET /reports/{r2}/evidence`: `1` HMAC link, `3` graph nodes, `2` graph edges → reviewed & `accepted` with audit reason.
  - `POST /patterns/drafts` → `PAT-001 v1` (`draft_only`) → `POST /approve` → `active`.
  - Unseen variant (`R3`: water utility persona + brand-new `DEMO_ACCOUNT_M13_VAR_99`): `risk=suspicious`, **`kb=matched`**, **`citations=[PAT-001:v1(sim=0.82)]`**, `quotes=2` grounded.
  - `POST /patterns/{id}/revoke` → `revoked` → `R4` (post-revoke variant): **`kb=no_match`, `citeCount=0`**, while historical `R3` preserved its snapshot with `cardCurrentStatus=revoked`.
  - Hard Negative (`R5` legitimate utility refund notice): **`risk=no_clear_indicators`**, `exclusions=2` (0 FP).
  - Insufficient Information (`R6` short vague message): **`risk=insufficient_information`**, `unknowns=2`.
  - Provider Failure (verified earlier against `HTTP 429`): returned `HTTP 503 AI_UPSTREAM_429`, persisted `status=failed`, `assessment=null`.

---

## Milestone M1.4 (Pilot Completed — Awaiting Owner Approval for Full Benchmark)
- **Status:** `IN_PROGRESS` (Pilot completed; full benchmark held pending owner approval of model lock & execution plan)
- **Diagnostic & Pilot Runs:**
  1. `v2 validation --baseline ALL` (`gemini-4-hydrogen` / burst setup): aborted at `Program.cs:169` (`HTTP 503` during 10-report `C` setup).
  2. `run-20261128-064202-v2-d-validation-live` (`gemini-4-hydrogen`, `v2 validation --baseline D`): `ErrorRate=0.8750` (`D_NO_CARDS`) / `1.0000` (`D`) due to `AI_UPSTREAM_503` and `AI_UPSTREAM_429` on flagship free-tier quota — confirms `gemini-4-hydrogen` is unsuitable for free-tier bulk evaluation.
  3. **`run-20261128-064452-v2-d-validation-live` (`gemini-3.5-flash-lite` + `gemini-embedding-001`, `v2 validation --baseline D`, $N=8$):** Exit `0`, **`ErrorRate=0.0000` (0 errors!)**:
     - `D_NO_CARDS`: `Coverage=0.8750` (7 decided, 1 abstained on ambiguous `CHAL-VAL-08`), `DecidedF1=1.0000` (`4 TP, 0 FP, 2 TN, 0 FN`), `DecidedFPR=0.0000`, `QuoteExistence=1.0000` (`25/25`), Median/P95 = `4128/4900 ms`, `8,614` prompt / `4,047` completion tokens (`24` logical calls).
     - `D`: `Coverage=0.8750`, `DecidedF1=1.0000`, `DecidedFPR=0.0000`, **`PatternRecall@5=1.0000` (`4/4`)**, `QuoteExistence=1.0000` (`26/26`), Median/P95 = `4391/5748 ms`, `17,383` prompt / `4,662` completion tokens (`24` logical calls).
     - Note: Gemini OpenAI-compat `/embeddings` returns `usage: null` (`reportEmbeddingTokens=0` reported).
     - Actual pilot cost on Google AI Studio Free Tier: **\$0.00**.
- **Known limitation / Risk for Full M1.4:**
  - `.env` currently still has `AI__ChatModel=gemini-4-hydrogen` (edited externally); must lock `AI__ChatModel=gemini-3.5-flash-lite` for reliable `0%` error execution.
  - Gemini Free Tier applies per-minute (RPM) and per-day (RPD) limits; running `v1` (`290`–`470` calls per split) continuously may need optional inter-request pacing (`--delay-ms`) or split baseline execution (`A`, `B`, `C`, `D`) if RPM triggers `429`/`503`.
- **Next action:** Stop and present pilot report + full M1.4 execution plan to owner for approval before running full `v1`/`v2` validation & held-out test benchmarks.

---

## Milestone M1.4 (Completed) & Task 6 Regression Closure — Full Live Benchmark V1/V2
- **Status:** `PASS_LIVE` (`$0.00` actual cost on Google AI Studio Free Tier; `0` errors across all 4 official runs)
- **Commits:** `eec09ec` (opt-in throttling/checkpoint/resume, `--frozen-config`, ambiguous & embedding-usage metric clarity, narrow SQLite/PG unique constraint check, PG `FOR UPDATE` on Reject/Revoke, real-PG V1→V2 race matrix, Gemini error contract tests) + benchmark report commit.
- **Locked Configuration (`configSha256: 4b7e63dd...`):** `Provider=Gemini`, `ChatModel=gemini-3.5-flash-lite`, `EmbeddingModel=gemini-embedding-001`, `EmbeddingDimension=1536`, `PromptVersion=v4.1`, `DescriptorVersion=desc-v1`, `TopK=5`, `MinimumSimilarity=0.65`.
- **Task 6 Regression Verification (`PASS`):**
  - `dotnet build ScamGraph.sln --no-restore` → Exit `0`, `0 Warning(s), 0 Error(s)`.
  - `REQUIRE_POSTGRES_TESTS=true` + `TEST_POSTGRES_CONNECTION`: **`21/21` unit tests + `12/12` integration tests (`0` failed, `0` skipped)** — verified real PostgreSQL `17.12` + `pgvector 0.8.7` V1→V2 approve/supersede, RAG retrieves ONLY V2, historical V1 citation preserved, stale PATCH 409, parallel Approve vs Reject `[OK, Conflict]`, parallel Approve V3 vs Revoke V2 (0 500s, <=1 active), Reset cleanup, narrow SQLite extended code (`2067`/`1555`) check, plus Gemini array 404/429/null-usage unit contracts & live Gemini `404` error handling check.
- **Official Live Benchmark Artifacts (Zero errors, `$0.00`):**
  1. `V2 validation (ALL)`: `evaluation/results/run-20261128-065500-v2-all-validation-live/` (`A` F1=N/A; `B/C/D_NO_CARDS/D` DecF1=`1.0000`, DecFPR=`0.0000`; `D` PatR@5=`1.0000`; `0` errors, `5` retries).
  2. `V1 validation (ALL)`: `evaluation/results/run-20261128-065859-v1-all-validation-live/` (`A` DecF1=`0.8500`, FPR=`0.7500`; `B/C/D_NO_CARDS/D` DecF1=`1.0000`, DecFPR=`0.0000`, PatR@5=`1.0000`; resumed cleanly via `--resume-dir` after transient network drop; `0` errors).
  3. `V2 held-out test (ALL, --frozen-config)`: `evaluation/results/run-20261128-092634-v2-all-test-live/` (`A` DecF1=`0.2500`, FPR=`0.2500`; `B/C/D_NO_CARDS/D` DecF1=`1.0000`, DecFPR=`0.0000`; `D` PatR@5=`1.0000`; `0` errors, `0` retries).
  4. `V1 held-out test (ALL, --frozen-config)`: `evaluation/results/run-20261128-093502-v1-all-test-live/` (`A` DecF1=`0.8387`, FPR=`0.5000`; `B` DecF1=`1.0000`; `C` DecF1=`1.0000`, PatR@5=`0.9667`; `D_NO_CARDS` DecF1=`1.0000`, PessF1=`0.9831`, Abstain=`1` on `SYN-FAMI-11`; `D` DecF1=`0.9836`, PessF1=`0.9836`, FPR=`0.0833` (`1` FP `SYN-BENG-25`), PatR@5=`1.0000`, QuoteGrounded=`1.0000`; `0` errors, `0` retries).
- **Benchmark Report:** `docs/V5_BENCHMARK_REPORT.md`.
- **Gate `G1` status:** Remains `BLOCKED` strictly pending `M1.5` (Owner-approved public HTTPS staging deployment & external E2E). All local M1 criteria (`M1.0`–`M1.4`) are now `PASS` / `PASS_LIVE`.
- **Next milestone recommendation (do not execute yet):** Present `docs/V5_BENCHMARK_REPORT.md` to owner for sign-off; request owner decision on **M1.5 (Staging HTTPS hosting choice)** and/or starting **M2 (ScamGraph Protect text-first)**.

---

## Task 0 (M1.4 Closure) & Milestone M2 (`ScamGraph Protect` Text-First) + M1.5 Prep (`2026-11-28`)
- **Status:** `PASS` / `PASS_LIVE` (Owner-approved execution of M2 ahead of M1.5; `G1` remains `BLOCKED` strictly pending public HTTPS staging deployment & External E2E)
- **Task 0 (`d0ce716`) — Provider Defaults & Benchmark Clarifications:**
  - Updated `.env.example`, `docker-compose.yml`, `src/ScamGraph.Api/appsettings.json`, and `README.md` to use **Google Gemini Free Tier** defaults (`https://generativelanguage.googleapis.com/v1beta/openai/`, `gemini-3.5-flash-lite`, `gemini-embedding-001`, 1536 dims) while keeping OpenAI configurable; verified `docker compose config -q`.
  - Refined `docs/V5_BENCHMARK_REPORT.md` without altering any locked `evaluation/results/*` artifacts: distinguished `824` recorded sample-level HTTP calls (`16` retries) from `~988` nominal expected provider calls, separated quote existence grounding from semantic correctness, explicitly recorded that `D` did not beat `B`/`C`/`D_NO_CARDS` on binary `Decided F1`, framed `SYN-BENG-25` RAG anchoring as a hypothesis, and added a 5-item M6 benchmark backlog.
- **Backend Feature Flags (Additive, Zero V4 Schema/Route Changes):**
  - Added `FeatureFlagsOptions` (`Features:ProtectEnabled=true`, `DiscoveryEnabled=false`, `DashboardEnabled=false`, `ImageInputEnabled=false`) in `ScamGraphOptions.cs`, `appsettings.json`, `Program.cs`, `Contracts/ApiContracts.cs` (`FeatureCapabilitiesDto` + optional `Features` on `SessionInfoResponse`), and `WorkspaceDemoService.cs`.
  - Added integration test `T22_SessionFeatureFlags_And_ReporterProjection_Privacy` in `tests/ScamGraph.IntegrationTests/ScamGraphAcceptanceIntegrationTests.cs` verifying default `Features`, runtime override (`ProtectEnabled=false`), role switching, and strict Reporter DTO exclusion of `extraction`, `entities`, `similarity`, `patternId`, and `versionId`.
- **Frontend M2 (`ScamGraph Protect` — Text-First, Mobile-First):**
  - Updated `src/scamgraph-web/src/api/{types.ts,client.ts}` (`FeatureCapabilities`, `AbortSignal` support), `src/context/SessionContext.tsx` (`sessionVersion` invalidation counter), `src/App.tsx` (`/` defaults to `/protect` when enabled, clean fallback when disabled, V4 routes preserved), and `src/components/AppLayout.tsx` (role-aware nav hiding Analyst links from Reporter while preserving V4 role-switch behavior on `/patterns`/`/investigation` → `/report`).
  - Added `src/pages/ProtectPage.tsx` and `src/features/protect/{protectUtils.ts,ScamInput.tsx,RiskResult.tsx,EvidenceHighlights.tsx,KnowledgeMatch.tsx,SafetyActionList.tsx}`: single focal textarea (`4000` max), 3 synthetic presets, default-unchecked synthetic consent gate, 4 outcome states (`suspicious`, `insufficient_information`, `no_clear_indicators`, `failed`), zero uncalibrated `%` or raw similarity floats, zero `"an toàn tuyệt đối"` promise, strict client-side safe projection, Vietnamese `422`/`429`/`503`/`409`/`401` mapping, `AbortController` + reset cleanup, and `ProtectPage.test.tsx` (6 unit tests).
- **M1.5 Staging Preparation Doc (No Cloud Deployment / Billing):**
  - Created `docs/V5_STAGING_HOSTING_PLAN.md` comparing Railway/Render, Fly.io, and VPS + Caddy + Docker Compose, alongside mandatory TLS/Env/Security checklist and External E2E verification steps.
- **Full M2 Verification Results:**
  - `dotnet build ScamGraph.sln -m:1 -nr:false` → Exit `0` (`0 Warning(s), 0 Error(s)`).
  - `REQUIRE_POSTGRES_TESTS=true` + `TEST_POSTGRES_CONNECTION` `dotnet test ScamGraph.sln --no-build -m:1` → Exit `0`, **`21/21` unit + `13/13` integration (`0` failed, `0` skipped)** against real PostgreSQL `17.12` + `pgvector 0.8.7`.
  - `npm --prefix src/scamgraph-web run test` → Exit `0`, **`9/9` passed** (`StatusBadges.test.tsx` 3 + `ProtectPage.test.tsx` 6).
  - `npm --prefix src/scamgraph-web run build` → Exit `0` (`tsc -b && vite build`).
  - Playwright E2E (`npm --prefix src/scamgraph-web run test:e2e` against built SPA + API `127.0.0.1:5095`) → Exit `0`, **`3/3` passed (`scamgraph-v4.spec.ts` 1 + `scamgraph-v5.spec.ts` 2 desktop/mobile `390x844`)**; screenshots saved at `docs/screenshots/v5-protect-{suspicious-desktop,mobile}.png`.
  - Live Docker Stack (`127.0.0.1:8088`, PG `17.12` + Gemini Free Tier): `/api/v1/health/live` = `200`, `/api/v1/health/ready` = `200`, `POST /api/v1/demo/workspaces` (`201`) & `GET /api/v1/session` (`200`) report `aiMode="live"` & `features.protectEnabled=true` (`M3-M5=false`); 2-call live Gemini `/protect` Playwright check (`suspicious` + `no_clear_indicators` hard negative, `leakedFields=[]`) → **`PASS_LIVE`** (`docs/screenshots/v5-protect-live-gemini.png`).

---

## Milestone M2.1 — ScamGraph Protect Consumer UX Redesign (`2026-11-28`)
- **Status:** `PASS` / `PASS_LIVE` — UX Acceptance **`PENDING_OWNER_REVIEW`** (awaiting Owner review of `docs/screenshots/v5-ux/*`; `G1` remains `BLOCKED` pending public HTTPS staging & External E2E; M3–M5 not started; zero backend C#, DB migration, AI prompt, or retrieval threshold edits).
- **Specification Created:** `docs/V5_UX_REDESIGN_SPEC.md` (repo/screenshot/state audit, dual-experience split, `#6D28D9` fintech palette tokens, 3-state journey, plain Vietnamese mappings, progressive disclosure, and 14-item acceptance checklist).
- **Frontend Architecture & State Redesign (`src/scamgraph-web/src/`):**
  - Separated consumer layout (`features/protect/{ProtectLayout,ProtectHeader,ProtectDemoMenu,ProtectHistoryDrawer,ProtectFooter,ProtectShieldIllustration,protectTheme}`) from operational V4 shell (`AppLayout` + `operateTheme`), preserving `/report`, `/investigation`, `/patterns`, RBAC, feature flags, CSRF, and `"Không gian chuyên viên (Demo)"` role switching (`App.tsx`).
  - Redesigned 3-state consumer journey (`Input` → `Analyzing` with indeterminate progress & safety reminder → `Result` replacing input form, scrolling & focusing heading ref, prioritizing *"Bạn nên làm gì ngay?"*).
  - Eliminated raw internal jargon on default consumer view (`refund_lure`, `advance_fee`, `account`, `domain`, `sender_real_identity`, `Pattern Card`, `Hard Negative`), tucked `PAT-xxx · vN` provenance + redacted highlights + exclusions + unknowns into `ProtectDetailsAccordion`, and added explicit revoked-card warning (`cardCurrentStatus === 'revoked'`).
  - Fixed all 5 state issues in `ProtectPage.tsx`: editing text / selecting another sample / `"Chỉnh sửa tin nhắn này"` / `"Kiểm tra nội dung khác"` invalidates stale results immediately; `sessionVersion` clears `text`, `result`, `history`, `consentChecked`, and aborts in-flight requests via `AbortController` + monotonic `requestSeqRef`; partial-progress `503` failure renders unified `"Chưa thể kiểm tra"` outcome preserving `reportId` for retry.
- **Visual QA Inspection & Polish:**
  - Inspected browser screenshots in `docs/screenshots/v5-ux/`; caught and fixed mobile (`320–390px`) header brand-to-history button overlap (`ProtectHeader.tsx`), removed duplicate secondary edit button inside `failed` card (`RiskResult.tsx`), and re-verified 6 viewports (`320×568`..`1440×900`) with bounding-box non-overlap checks.
- **Verification Results (Post-Final Edit, Mock vs Live Separated):**
  - `npm --prefix src/scamgraph-web run test` → Exit `0`, **`9/9` passed** (`StatusBadges.test.tsx` 3 + `ProtectPage.test.tsx` 6).
  - `npm --prefix src/scamgraph-web run build` → Exit `0` (`tsc -b && vite build`).
  - Playwright E2E (`npm --prefix src/scamgraph-web run test:e2e`, built SPA on `127.0.0.1:5095`, `AI__Mode=mock`) → Exit `0`, **`3/3` passed (`10.0s`)**: `scamgraph-v4.spec.ts` (`4.8s`) + `scamgraph-v5.spec.ts` (`7.7s` full consumer/analyst/history/503/reset + `1.3s` responsive sweep across `320×568`, `360×800`, `390×844`, `768×1024`, `1024×768`, `1440×900`).
  - Live Docker Stack (`127.0.0.1:8088`, PG `17.12` + `gemini-3.5-flash-lite` + `gemini-embedding-001`): rebuilt cleanly with updated UX; 2-call live Gemini `/protect` check (`suspicious` + `no_clear_indicators` disclaimer, `leakedFields=[]`) → **`PASS_LIVE`** (`docs/screenshots/v5-ux/11-live-gemini-suspicious-{viewport,full}.png`).
  - Video note: `recordVideo` skipped gracefully because `ffmpeg` binary is not bundled in local `ms-playwright` cache; all required viewport and full-page screenshots captured and visually verified.

---

## Milestone M2.1.1 — Final Protect Correctness Fixes (`b9d4554`, `2026-11-28`)
- **Status:** `PASS`
- **Changes:**
  - Separated historical card provenance badge (`active` / `superseded` / `revoked`) in `protectUtils.ts`, `KnowledgeMatch.tsx`, `ProtectDetailsAccordion.tsx`.
  - Fixed failed-result privacy (`hasVerifiedRedactedSource`), draft vs history state isolation (`draftPendingReportId`), and separated neutral entity context (`"Thông tin được đề cập"`) in `EvidenceHighlights.tsx`.
  - Verified `10/10` Vitest + `tsc -b && vite build` + `3/3` Playwright E2E; committed at `b9d4554`.

---

## Milestone M3 — Emerging Scam Discovery (`2026-11-28`)
- **Status:** **`PASS` / `PASS_LIVE`** (`G3 = PASS`; `G1` remains `BLOCKED` pending public HTTPS staging & External E2E)
- **Backend & Database:**
  - Added `DiscoveryOptions` + validator (`ScamGraphOptions.cs`), enabled `Features:DiscoveryEnabled=true` (`appsettings.json`, `docker-compose.yml`, `.env.example`), added DTOs (`DiscoveryContracts.cs`), entities/constraints (`Entities.cs`, `ScamGraphDbContext.cs`), and additive EF Core migration `20261128130642_AddDiscoveryCandidates` (`discovery_candidates`, `discovery_candidate_reports`).
  - Implemented deterministic complete-link clustering (`ReportClusteringService.cs`, `complete-link-v1`, 0 LLM calls during scan, `no_active_cards` vs `below_threshold` vs `409 DISCOVERY_COVERAGE_UNAVAILABLE`), scan rate-limit & concurrency single-flight (`QuotaAndConcurrencyGuard`), atomic single-transaction draft creation/linking (`PrepareDraftInternalAsync` + `PersistPreparedDraftInTransactionAsync` in `PatternLifecycleService.cs` & `DiscoveryReviewService.cs` with `FOR UPDATE` lock order `workspaces -> discovery_candidates -> patterns`), reset generation isolation (`WorkspaceDemoService.cs`), and 5 Analyst-only CSRF-protected endpoints (`/api/v1/discovery/*` in `Program.cs`).
- **Frontend `/discovery`:**
  - Updated `api/types.ts`, `api/client.ts`, `AppLayout.tsx` (Analyst-only nav gated by `discoveryEnabled`), `App.tsx` (`DiscoveryRouteGuard`), and created `pages/DiscoveryPage.tsx` + `features/discovery/{ScanControls,CandidateList,CandidateDetail,ReviewActions}.tsx` (decimal `0.xx` metrics with zero `%`, representative & grounded evidence quotes, control-member warning when `riskLevel !== 'suspicious'` or `exclusionChecks` matched, stale banner, `"Rà soát và tạo bản nháp"` → `/patterns?selected=...`).
- **Verification Results:**
  - `dotnet build ScamGraph.sln` → `0 Warning(s), 0 Error(s)`.
  - `REQUIRE_POSTGRES_TESTS=true` + `TEST_POSTGRES_CONNECTION`: **`25/25` unit (`DiscoveryClusteringTests.cs`) + `16/16` integration (`DiscoveryIntegrationTests.cs` + `PostgresRealDbTests.cs` + `T22`, `0` failed, `0` skipped)**.
  - `npm --prefix src/scamgraph-web run test && build`: **`14/14` Vitest passed** (`DiscoveryPage.test.tsx` + `ProtectPage` + `StatusBadges`), `tsc -b && vite build` `0` errors.
  - Playwright E2E (`scamgraph-v4.spec.ts` + `scamgraph-v5.spec.ts` M2.1 + M3 Discovery): **`4/4` passed** (`10.0s`).
  - Live Docker (`127.0.0.1:8088`, PG `17.12` + Gemini Free Tier `$0.00`): scanned 5 reports (3 task-scam + 1 police impersonation + 1 benign bank alert) → `1` cohesive cluster (`cohesion=0.8033`, `meanSimilarity=0.8102`, `coverageStatus=no_active_cards`) → generated & approved `PAT-001` → `/protect` matched unseen variant (`"Thủ đoạn tương tự"`). Screenshots in `docs/screenshots/v5-discovery/` & report [`docs/V5_DISCOVERY_REPORT.md`](./V5_DISCOVERY_REPORT.md).

---

## Milestone M3.1 — Targeted Concurrency Hardening (`6830ad9`, `2026-11-28`)
- **Status:** `PASS`
- **Changes:**
  - Added canonical PostgreSQL `FOR UPDATE` workspace lock ordering (`workspaces -> discovery_candidates -> pattern_cards -> reports`) in `WorkspaceLockHelper.cs`, applied across `PatternLifecycleService.cs`, `DiscoveryReviewService.cs`, `ReportAnalysisWorkflowService.cs`, and `EmergingPatternService.cs`.
  - Guarded AI draft preparation against concurrent workspace reset (`CurrentGeneration` re-check after lock acquisition), revalidated member latest vector snapshot (`AnalysisId`/model/dimension/descriptor) before writing `discovery_candidates`, and made `create-draft` replay return the live `PatternCards.Status` (`draft_only` / `active` / `revoked`).
  - Added PG race test `M3_1_Postgres_SharedLocks_ResetDuringDraft_MemberReanalysis_ReplayStatus_And_ActiveKbCoverage` and reproducible runner `scripts/reproduce-m3-discovery-demo.mjs`.
- **Verification:** `dotnet build ScamGraph.sln -m:1 -nr:false` (`0` warnings/errors) + `REQUIRE_POSTGRES_TESTS=true` `dotnet test ScamGraph.sln` (**`25/25` unit + `17/17` integration, `0` skipped**).

---

## Milestone M4 — Fraud Intelligence Workspace & Analyst Layout Redesign (`2026-11-28`)
- **Status:** **`PASS` / `PASS_LIVE`** (`G4 = PASS`; `G1` remains `BLOCKED` pending public HTTPS staging & External E2E)
- **Backend & Configuration:**
  - Enabled `Features:DashboardEnabled=true` in `ScamGraphOptions.cs`, `appsettings.json`, `docker-compose.yml`, and `.env.example`.
  - Created `Contracts/DashboardContracts.cs`, `Features/Dashboard/DashboardQueryService.cs`, and mapped `GET /api/v1/dashboard/overview?days=7` in `Program.cs` (Analyst only, `days` validated `1..30`, PostgreSQL `IsolationLevel.RepeatableRead` read-only snapshot, report-level `Period` counts, `unknownAssessmentReports`, workspace-wide `Knowledge` & `Queues`, batched live `discoveryStaleExcluded`, zero-filled UTC `Trend` with `isPartialDay`, deterministic `Briefing` links, `0` AI calls & `0` quota increments, zero raw text columns queried).
- **Frontend & Discovery UX Polish:**
  - Unified `#6D28D9` theme in `theme.ts`, redesigned `AppLayout.tsx` with `248px` persistent desktop Sidebar + responsive `390×844` mobile Drawer + compact top bar + Demo & AI popover + Reset dialog, without altering `ProtectLayout.tsx`.
  - Added `/workspace` route & `WorkspaceRouteGuard` in `App.tsx`, `pages/DashboardPage.tsx`, `features/dashboard/{MetricsOverview,IntelligenceBriefing,ReportTrendChart,AnalystTaskQueue}.tsx` (inline dual-series SVG chart + accessible data table toggle + `AbortController`), deep-link query filters across `DiscoveryPage.tsx`, `InvestigationPage.tsx`, `PatternsPage.tsx`, and Discovery domain labels / collapsible metadata (`discoveryUtils.ts`, `CandidateList.tsx`, `CandidateDetail.tsx`, `ReviewActions.tsx`).
- **M1.5 Staging Readiness Scripts & Proposal:**
  - Created `scripts/staging-live-smoke.mjs` & `scripts/reproduce-m4-workspace-demo.mjs` and updated [`docs/V5_STAGING_HOSTING_PLAN.md`](./V5_STAGING_HOSTING_PLAN.md) with Render Free + Neon PG 17 vs Fly.io `sin --ha=false` comparison and physical Gemini call accounting.
- **Verification Results (Post-Final Edit):**
  - `REQUIRE_POSTGRES_TESTS=true` `dotnet test ScamGraph.sln -m:1 --no-restore`: **`25/25` unit + `19/19` integration (`0` failed, `0` skipped — 6/6 real PostgreSQL 17 suites)**.
  - `npm --prefix src/scamgraph-web run test && build`: **`17/17` Vitest passed** (`DashboardPage.test.tsx` + `DiscoveryPage` + `ProtectPage` + `StatusBadges`), `tsc -b && vite build` `0` errors.
  - Playwright E2E (`127.0.0.1:5095`, `ASPNETCORE_ENVIRONMENT=Testing`, `AI__Mode=mock`): **`5/5` passed (`12.4s`)**.
  - Live Docker (`127.0.0.1:8088`, PG `17.12` + Gemini Free Tier `\$0.00`) via `scripts/reproduce-m4-workspace-demo.mjs`: captured all 7 verified screenshots in `docs/screenshots/v5-workspace/` (`totalReports=7`, `analyzedReports=6`, `suspiciousReports=5`, `noClearIndicatorsReports=1`, `pendingReports=1`, `activeCards=1`, `draftVersions=1`, `evidenceCandidates=1`, `discoveryStaleExcluded=1`), full report at [`docs/V5_WORKSPACE_REPORT.md`](./V5_WORKSPACE_REPORT.md).

---

## Milestone M1.5 (Prep Complete: `M1.5A–M1.5D` & `M1.5F`, `2026-11-29`) — Render + Neon Staging Hardening
- **Status:** `IN_PROGRESS` (`G1` remains **`BLOCKED`** pending Owner account deployment `M1.5E` + External Live E2E `M1.5G`)
- **Quota & Attempt Protection (`M1.5B`):**
  - Added `Ai:MaxRetriesPerCall` (default `1`), `Ai:MinRequestSpacingMs`, and `Demo:GlobalDailyProviderAttemptLimit` (`ScamGraphOptions.cs`, `QuotaAndConcurrencyGuard`, `OpenAiProviderClient.cs`), tracking `ChatCalls`, `ChatRetries`, `EmbeddingCalls`, and `EmbeddingRetries` separately and enforcing HTTP `429 GLOBAL_DAILY_ATTEMPT_BUDGET_EXCEEDED` before provider calls without mock fallback.
  - Corrected staging math in [`docs/V5_STAGING_HOSTING_PLAN.md`](./V5_STAGING_HOSTING_PLAN.md): `1` analysis = `3` normal HTTP calls (`2 Chat + 1 Embed`), worst-case **`6` HTTP attempts (`4 Chat + 2 Embed`)** under `MaxRetriesPerCall=1`; `render.yaml` locks cautious `GlobalDailyRequestLimit=30` + `GlobalDailyProviderAttemptLimit=180` + `MaxConcurrentInferences=1`.
- **Production Security, Reverse Proxy & TTL Cleanup (`M1.5C`–`M1.5D`):**
  - Added `Security:ProxyTrustMode` (`LoopbackOnly` | `Render`), `RawPeerIpCaptureMiddleware`, and `ClientIpResolver` (`SecurityContextAndMiddleware.cs`, `Program.cs`, `WorkspaceDemoService.cs`) enforcing RFC1918/loopback proxy trust boundary (`CF-Connecting-IP`/`True-Client-IP`/`X-Forwarded-Proto`), normalizing `::ffff:10.x.x.x`, and ignoring spoofed headers from untrusted public peers.
  - Added `WorkspaceRetentionCleaner` + `ExpiredWorkspaceCleanupHostedService` (`WorkspaceRetentionCleaner.cs`) for bounded batched cleanup of expired workspaces (`FOR UPDATE SKIP LOCKED`, skips `InFlight` analyses, leaves `GlobalQuotaCounters` untouched).
  - Tightened `Production` Postgres default-password rejection & `/api/v1/health/ready` checks (`pg_extension vector`, pending migrations, rejecting `SqliteFallback`), created Render Free blueprint [`render.yaml`](../render.yaml), initial [`docs/V5_PUBLIC_DEMO_GUIDE.md`](./V5_PUBLIC_DEMO_GUIDE.md), sanitized [`m3-live-docker-results.sanitized.json`](./evidence/m3-live-docker-results.sanitized.json) and [`m4-live-docker-results.sanitized.json`](./evidence/m4-live-docker-results.sanitized.json).
- **Smoke & External Acceptance Tooling (`M1.5F`–`M1.5G`):**
  - Rewrote [`scripts/staging-live-smoke.mjs`](../scripts/staging-live-smoke.mjs) (`STAGING_URL`/`E2E_BASE_URL`, opt-in `RUN_LIVE_ANALYZE=true`, `0` AI calls default, JS secret scan, `SameSite=Lax` + `HttpOnly`/`Secure` cookies, CSRF `403`, Analyst RBAC `403`, cross-workspace `404`, `/dashboard/overview` & `/discovery/*` schema, sanitized JSON output).
  - Created [`scripts/external-live-acceptance.mjs`](../scripts/external-live-acceptance.mjs) for M1.5G public HTTPS verification.
- **Verification Results:**
  - `dotnet build ScamGraph.sln -m:1 -nr:false --no-restore`: `0 Warning(s), 0 Error(s)`.
  - `REQUIRE_POSTGRES_TESTS=true` `dotnet test ScamGraph.sln -m:1 --no-build`: **`25/25` unit + `23/23` integration (`0` failed, `0` skipped — 7/7 real PostgreSQL suites including `StagingReadinessIntegrationTests`)**.
  - `npm --prefix src/scamgraph-web run test && build`: **`17/17` Vitest**, `tsc -b && vite build` `0` errors.
  - Playwright E2E (`127.0.0.1:5095`, `ASPNETCORE_ENVIRONMENT=Testing`): **`5/5` passed (`13.3s`)**.
  - Production Docker container under `--memory=512m` (`DOTNET_GCHeapHardLimitPercent=75`): ready in `3507 ms`, **`65.17 MiB / 512 MiB` (`12.73%`)**, local `staging-live-smoke.mjs` (`0` AI calls) → `PASS_STAGING_SMOKE`.

---

## Milestone M1.5 Closure (`M1.5E–M1.5H`, `2026-11-29`) — Public HTTPS Deployment & Gate `G1 = PASS`
- **Status:** **`PASS_LIVE`** (**`G1 = PASS`**; **`G7` remains `BLOCKED`** awaiting M6 & M7)
- **Public Staging Environment (`\$0`):**
  - URL: `https://scamgraph-v5.onrender.com` (Render Free Docker Web Service, `1` replica, `512 MB` RAM, Singapore, deployed from `upgrade/scamgraph-v5` commit `80ca587`) + Neon Free PostgreSQL 17 + `pgvector` + Google Gemini Free Tier (`15 RPM`, `250K TPM`, `500 RPD` verified on Google AI Studio).
- **External Smoke (`M1.5F`, `0` AI calls):** `staging-live-smoke.mjs` passed against `https://scamgraph-v5.onrender.com` (`v5-staging-smoke.sanitized.json`): `/health/live` `200` (`622 ms`), `/health/ready` `200` (`107 ms`), SPA JS bundle `0` secret leaks, `sg_session`/`sg_csrf` `Secure; SameSite=Lax`, CSRF `403`, Analyst RBAC `403`, cross-workspace `404` (`WS-265B72` vs `WS-AAB007`), `/dashboard/overview` & `/discovery/scan` `200`.
- **External Live Acceptance (`M1.5G`):** Ran against `https://scamgraph-v5.onrender.com` (`v5-staging-live-acceptance.sanitized.json`, 8 screenshots in `docs/screenshots/v5-staging/`):
  - `WS-FA940F` Protect task-scam #1 (`Khoan chuyển tiền!`, `allGrounded=true`, `leakedKeys=[]`) → 3 reports + `0`-AI Discovery scan (`cohesiveClusterCount=0` fallback cleanly to `/investigation`) → `PAT-001` `draft_only` (`activeCards=0`) → Approve `PAT-001 · v1` → unseen variant RAG matched (`"Thủ đoạn tương tự"`, `retrievalStatus=matched`) → Revoke (`activeCards=0`, historical citation `PAT-001 v1` preserved with `cardCurrentStatus=revoked`) + mobile `390×844` drawer & Protect (`overflow <= 2px`).
  - Verified live Render proxy IP rate limiting (`HTTP 429 WORKSPACE_CREATE_RATE_LIMIT` after 5 workspace creates/hour from the test client IP).
- **Owner Review Note:** Owner accepted public staging conditionally (`G1 = CONDITIONALLY_ACCEPTED`), scheduling M6.0 external closure items (status granularity `PASS/FAIL/BLOCKED_BY_QUOTA/NOT_RUN`, public post-revoke RAG exclusion & Discovery verification) for M6 Stage 4.
- **Release Docs (`M1.5H`):** Created [`docs/V5_STAGING_DEPLOYMENT_REPORT.md`](./V5_STAGING_DEPLOYMENT_REPORT.md) and updated [`docs/V5_PUBLIC_DEMO_GUIDE.md`](./V5_PUBLIC_DEMO_GUIDE.md), [`docs/V5_STAGING_HOSTING_PLAN.md`](./V5_STAGING_HOSTING_PLAN.md), [`docs/V5_IMPLEMENTATION_PLAN.md`](./V5_IMPLEMENTATION_PLAN.md), [`docs/V5_TEST_REPORT.md`](./V5_TEST_REPORT.md), and [`docs/V5_RELEASE_CHECKLIST.md`](./V5_RELEASE_CHECKLIST.md).

---

## Milestone M6 Stage 1 (`2026-11-29`) — Hybrid AI Verification, Separate RPM Pacing, EvalRunner Upgrade & Full Local Live E2E
- **Status:** **`PASS_LIVE`** *(Stopped cleanly at end of Stage 1 for Owner review before Stage 2 large dataset benchmarks; V4 frozen files untouched; Render production provider/secrets untouched)*
- **Hybrid AI Provider & Quota/Key Hardening (`d47c669` + Stage 1):**
  - Chat: `AI__ChatProtocol=AnthropicMessages`, `AI__BaseUrl=https://1gw.gwai.cloud/v1`, `AI__ChatModel=gemini-3.8-flash`, `AI__AnthropicMaxTokens=4096`, `AI__TimeoutSeconds=60`. *(Gateway `model` identity `gemini-3.8-flash` is flagged `modelIdentityUnverifiedViaGateway: true`; never benchmarked directly against V4 `gemini-3.5-flash-lite` as an ablation.)*
  - Embedding: `AI__EmbeddingBaseUrl=https://generativelanguage.googleapis.com/v1beta/openai/`, `AI__EmbeddingModel=gemini-embedding-001`, `AI__EmbeddingDimension=1536`, `AI__MinEmbeddingSpacingMs=1000` (inside Owner-verified `100 RPM / 30,000 TPM / 1,000 RPD` Google AI Studio quota).
  - Separated `_chatSpacingSemaphore` and `_embeddingSpacingSemaphore` in `QuotaAndConcurrencyGuard` (`SecurityContextAndMiddleware.cs`), added `DemoOptions.GlobalDailyChatAttemptLimit` & `GlobalDailyEmbeddingAttemptLimit`, documented `CounterScopeIsProcessLocal=true` on `ProviderAttemptSnapshot` (distinguishing process-local physical HTTP counters from PostgreSQL-persisted `global_quota_counters`), and enforced mandatory distinct `AI__EmbeddingApiKey` whenever `EmbeddingBaseUrl` is cross-origin from `BaseUrl` (`EnsureConfiguredForLive()` in `OpenAiProviderClient.cs`).
  - Updated `docker-compose.yml`, `.env.example`, and added separate staging defaults `AI__MinChatSpacingMs=4500` / `AI__MinEmbeddingSpacingMs=1000` in [`render.yaml`](../render.yaml) (keeping Gemini Free Tier production model unchanged).
- **`EvalRunner` Hybrid + M1.4 Backlog Upgrades (`evaluation/runner/{Program.cs,EvaluationCore.cs}`):**
  - Fixed `LoadAiOptionsFromEnv` to read all Hybrid/pacing/retry/timeout env vars + safe `--load-dotenv` (no secret printing) and credential cross-origin check.
  - Extended `FrozenConfigSnapshot` & `ComputeConfigSha256` with backward compatibility (exact V4 SHA-256 preserved for single-endpoint `OpenAiChatCompletions`, distinct hash enforced for Hybrid/Anthropic).
  - Closed all M1.4 backlog items: deterministic LF-normalized SHA-256 (`ComputeNormalizedLfSha256`), `--resume-dir` check on `aiMode` & `baselinesExecuted`, `priorFailedAttemptsFromCheckpoint` accounting, `setupAccounting` (`chatHttpCalls/retries`, `embedHttpCalls/retries`, `setupEmbeddingUsageStatus`), and upgraded 6-operation `--live-smoke` with `--out`.
- **Verification Results:**
  - `dotnet build ScamGraph.sln -m:1 -nr:false` → `0 Warning(s), 0 Error(s)`.
  - `REQUIRE_POSTGRES_TESTS=true` `dotnet test ScamGraph.sln -m:1 --no-build` → **`30/30` Unit + `23/23` PostgreSQL Integration (`0` skipped)** (`AiAdapterContractTests.cs`, `EvaluationMetricsAndIntegrityTests.cs`).
  - `npm --prefix src/scamgraph-web run test && build` + Playwright V4+V5 E2E (`5095`) → **`17/17` Vitest** + **`5/5` Playwright (`20.0s`)**.
  - `EvalRunner --live-smoke --out docs/evidence/m6-stage1-hybrid-live-smoke.json` → **`PASS_LIVE`** (`6/6` ops, `0` retries, `26,073` prompt / `16,026` completion tokens).
  - Local Docker Hybrid Live E2E (`scripts/reproduce-m6-hybrid-e2e.mjs`, `127.0.0.1:8088`, `WS-B57AB3`) → **`PASS_LOCAL_DOCKER_HYBRID_E2E`** (`6`-report cohort + Discovery `1` candidate `3/3` task scam `cohesion=0.8470`, `meanSimilarity=0.8683`, `0` control merges + pre-revoke RAG `matched` + revoke historical `revoked` + post-revoke RAG `no_match`, `citationsCount=0`; DB telemetry `n=8`: **P50=`25,446 ms`, P95=`28,421 ms`**, `66,591` prompt / `54,111` completion tokens, `0` retries, `0%` structured output failures, `100%` grounded quotes; 6 screenshots in `docs/screenshots/v5-m6-stage1/` & [`docs/evidence/m6-stage1-local-docker-e2e.sanitized.json`](./evidence/m6-stage1-local-docker-e2e.sanitized.json)).


---

## Milestone M6 Stage 2 (`2026-11-29` – `2026-12-03`) — Stage 2A Hardening, Discovery V5 (100%), Prevention V5 Validation (100%) & Held-Out Test Checkpoint (~85%)
- **Status:** **`CLOSED_WITH_QUOTA_CHECKPOINT`** *(Owner approved closing Stage 2 without additional Chat API calls after `1gw.gwai.cloud` returned 3 consecutive `HTTP 429`s on Held-Out Test resume; `G1 = CONDITIONALLY_ACCEPTED`, `G6 = IN_PROGRESS`, `G7 = BLOCKED`; frozen V4 files and public Render config untouched)*
- **Stage 2A Technical Hardening:**
  - Disabled HTTP auto-redirects across API (`Program.cs`, `OpenAiProviderClient.cs` → `503 AI_UPSTREAM_REDIRECT_BLOCKED` on `3xx`) and `EvalRunner` (`RunnerInfrastructure.cs`) to prevent cross-origin `x-api-key`/`Bearer` leakage; added HTTP `302` unit contract test (`AiAdapterContractTests.cs`).
  - Hardened `SocketsHttpHandler` (`ConnectTimeout=15s`, `PooledConnectionLifetime=2m`, `PooledConnectionIdleTimeout=45s`) + `.WaitAsync(hardTimeout + 5s)` + `AI_NETWORK_ERROR` retry in `OpenAiProviderClient.cs` to prevent Windows SChannel read hangs.
  - Verified gateway token accounting via 1-call `max_tokens=512` probe (`1gw.gwai.cloud` returns `thinking` + `tool_use` and includes `thinking_tokens` inside `usage.output_tokens`) and authored [`docs/V5_HYBRID_PROVIDER_REPORT.md`](./V5_HYBRID_PROVIDER_REPORT.md).
- **Stage 2B–2D Datasets & `EvalRunner` V5 Upgrades:**
  - Authored `scripts/generate-v5-datasets.mjs` and generated synthetic Vietnamese datasets `evaluation/data/{support_pattern_cards_v5.json,prevention_v5.jsonl,discovery_v5.jsonl,manifest_v5.json}` (`6` cards, `72` prevention samples, `96` discovery reports across `12` cohesive families + controls/traps, zero split leakage).
  - Implemented `evaluation/runner/{RunnerInfrastructure.cs,DiscoveryEvalRunner.cs,StabilityEvalRunner.cs}` (`v5.2` manifest, `--support-cache` provenance verification, `--task discovery`, `--task stability`, `paired_ablation_diff.json`, `semantic_review_sheet.json` with `PENDING_HUMAN_REVIEW`, accurate failed-attempt HTTP tracking).
- **Stage 2E–2F Live Evaluation & Reports:**
  - **Discovery V5 (100% Complete — [`docs/V5_DISCOVERY_EVALUATION_REPORT.md`](./V5_DISCOVERY_EVALUATION_REPORT.md)):** Cold-Start (`0.78`) surfaced `4/4` Validation (`PairF1=0.6047`, `Purity=0.8667`, `0` benign FPs) and `7/8` Held-Out Test (`5/5` novel families, `PairF1=0.7586`, `Purity=0.8833`, `0` benign FPs, `0` scan AI calls). Identified critical calibration finding: `PatternCoverageThreshold = 0.65` suppresses `100%` of novel clusters on `gemini-embedding-001` (`NovelFamilyRecall = 0.0000` on both splits; validation-only offline cosine diagnostic showed cross-family baseline `~0.73–0.76` vs known `0.8870–0.8933`). Production `0.65` kept unchanged in Stage 2.
  - **Prevention V5 (`ALL` — [`docs/V5_EVALUATION_REPORT.md`](./V5_EVALUATION_REPORT.md)):** Validation `ALL` (`20×5`) 100% complete (`B/C/D_NO_CARDS/D` `DecidedF1=1.0000`, `FPR=0.0000`, `riskChangedCount=0` paired `D_NO_CARDS` vs `D`); Held-Out Test checkpointed at ~85% (`A/B/C` 40/40, `D_NO_CARDS` 34/40, `D` 0/40 `incomplete_quota_exhausted` on gateway `HTTP 429`); Stability `NOT_RUN` due to same blocker. Documented root cause of ~5–10% `InvalidOperationException` in `ParseAndValidateExtractionPayload`.
- **Post-Stage-2 Verification:** `dotnet build ScamGraph.sln -m:1 -nr:false` (`0` warnings/errors); `dotnet test ScamGraph.sln -m:1 --no-build` → **`31/31` Unit + `16/16` SQLite Integration (`0` failed; `7` PG suites skipped with Docker Desktop stopped)**.

---

## Product Completion Mode (`2026-12-03`) — Core Product Fixes, Guided Demo, M5 Image MVP, Live Gemini Rehearsal & Contest Docs
- **Status:** **`READY_FOR_OWNER_PUSH`** (`G5 = PASS_LOCAL_LIVE`, `G6 = PASS_PRODUCT_SCOPE`, `G7 = BLOCKED` awaiting Owner `git push` + M7 media)
- **Commits:**
  - `424f9bb`: Phase A — Discovery Option A+ (`PatternCoverageThreshold = 0.75`, `AlgorithmVersion = "complete-link-v2"`), additive migration `AddReportContentFingerprint`, HMAC exact dedup, `ValueKind`-safe JSON parser + HTTP `408` retry.
  - `9eec589`: Phase B — `POST /api/v1/demo/workspaces/current/load-sample-case` (`15` synthetic reports + `PAT-001`, `0` AI calls on load, idempotent), 8-step `GuidedJourneyContext`/`GuidedJourneyBar`, `/protect` 2-option Guided Entry banner, Step 7 unseen eSIM variant pre-fill.
  - `c627d28`: Phases C & D — M5 Image Intelligence MVP (`SkiaSharp 3.116.1`, `POST /api/v1/inputs/image/extract` `2 MiB + 64 KiB` cap keeping global `64 KB`, EXIF/XMP/ICC stripping, OpenAI + Anthropic Vision adapter, `syntheticConfirmed=true` + OTP/secret guard, `ImageInput` + `ExtractedTextReview` UI tabs) + V5 `favicon.svg`, `<title>`/OG metadata, `RouteTitleUpdater`, CandidateDetail disclaimer.
  - `f81aaa2`: Phase E — `ProductCompletionIntegrationTests.cs`, 2 new Playwright tests in `scamgraph-v5.spec.ts` (`7/7` E2E PASS `16.6s`), `DeterministicMockAiServices` eSIM parity, `T22` update (`ImageInputEnabled=true`).
  - `dd8596b`: Phase F config — `render.yaml` (`Features__ImageInputEnabled=true`, `Discovery__PatternCoverageThreshold=0.75`, `Discovery__AlgorithmVersion=complete-link-v2`) & `scripts/v5-final-public-acceptance.mjs`.
- **Verification Summary:** `34/34` Unit, `18/18` SQLite Integration (`7` PG skipped — host Docker Desktop unavailable -> `BLOCKED`), `17/17` Vitest, `7/7` Playwright E2E, `m5-vision-smoke.sanitized.json` (`HTTP 200`), and full live Gemini acceptance rehearsal `v5-local-live-acceptance.sanitized.json` (**`PASS` 6/6**, 8 screenshots in `docs/screenshots/v5-final/`). `git push origin upgrade/scamgraph-v5` blocked by non-interactive GCM in this terminal session (`fatal: could not read Username`); ready for Owner one-command push and live Render verification.
- **Full Handover Report:** [`docs/V5_PRODUCT_COMPLETION_REPORT.md`](./V5_PRODUCT_COMPLETION_REPORT.md).
