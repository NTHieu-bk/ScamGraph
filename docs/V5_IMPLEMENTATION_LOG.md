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
