# ScamGraph V5 — Test & Verification Report (`V5_TEST_REPORT.md`)

Updated: `2026-11-28T13:26:00Z` (UTC)  
Branch: `upgrade/scamgraph-v5` (M3 Emerging Scam Discovery)  
Status Vocabulary: `NOT_RUN`, `BLOCKED`, `PASS`, `PASS_MOCK`, `PASS_LIVE`, `FAIL`, `DEFERRED`

> Lưu ý trung thực: Không chỉnh sửa lịch sử kiểm thử V4 trong [`docs/TEST_REPORT.md`](./TEST_REPORT.md). Chi tiết đối chứng đầy đủ nằm tại [`docs/V5_BENCHMARK_REPORT.md`](./V5_BENCHMARK_REPORT.md).

---

## 1. Kết quả Kiểm thử M1.0 – M1.4 & Task 6 (`2026-11-28`)

| Hạng mục | Lệnh thực thi | Exit Code | Môi trường | Kết quả thực tế | Trạng thái |
|---|---|---|---|---|---|
| M1.0 Git Checkpoint | `git switch -c upgrade/scamgraph-v5` | `0` | Git local | Nhánh sạch từ `7e708a5`, `.env` ignored, `REAL_SECRET_IN_HISTORY=False` | `PASS` |
| M1.1 + Task 6 Full Regression (Real PG 17 + `pgvector`) | `REQUIRE_POSTGRES_TESTS=true` + `TEST_POSTGRES_CONNECTION` `dotnet test ScamGraph.sln --no-build` | `0` | `.NET 10.0.404`, Docker `29.9.3`, `PostgreSQL 17.12`, `vector=0.8.7` | **`21/21` unit + `12/12` integration (`0` failed, `0` skipped)**; bao gồm cả 3 suite PostgreSQL thật (`R04_R05`, `M1_1`, `M1_4` V1→V2 supersede/RAG/race matrix), narrow SQLite error codes (`2067`/`1555`), metric accounting & Gemini adapter contract tests | `PASS` |
| M1.2 Dependency Security Audit | `dotnet list ... --vulnerable --include-transitive` + `npm audit --omit=dev` | `0` | `.NET 10.0.404` / Node `v24.14.1` | NuGet: **0 vulnerable** (`385e314`, `0 Warning(s)`); npm prod: **0 vulnerable**; npm dev: 3 dev-only advisories (`vitest@3.2.7`) đã đánh giá | `PASS` |
| M1.3 Live Smoke + Full E2E + Gemini Failure | `--live-smoke` + 10-step Docker live E2E + Gemini `404` live check | `0` | Docker live stack (`127.0.0.1:8088`, PG `17.12`, Gemini `gemini-3.5-flash-lite` + `gemini-embedding-001`) | `live-smoke-20261128-063814.json` (5/5 ops), 10/10 E2E steps, hard neg `no_clear_indicators`, insufficient info `insufficient_information`, live Gemini `404` → `AI_UPSTREAM_404` (`503`) | `PASS_LIVE` |
| M1.4 Validation `V2` (`ALL`) | `--dataset v2 --baseline ALL --split validation --ai-mode live` | `0` | Live Gemini Free Tier (`$0.00`) | `0` errors (`5` retries); `A` F1=`N/A`; `B/C/D_NO_CARDS/D` DecF1=`1.0000`, DecFPR=`0.0000`; `D` PatR@5=`1.0000` (`run-20261128-065500-v2-all-validation-live`) | `PASS_LIVE` |
| M1.4 Validation `V1` (`ALL`) | `--dataset v1 --baseline ALL --split validation --ai-mode live` (+ `--resume-dir`) | `0` | Live Gemini Free Tier (`$0.00`) | `0` errors; `A` DecF1=`0.8500`, FPR=`0.7500`; `B/C/D_NO_CARDS/D` DecF1=`1.0000`, DecFPR=`0.0000`, PatR@5=`1.0000`, Quote=`1.0000` (`run-20261128-065859-v1-all-validation-live`) | `PASS_LIVE` |
| M1.4 Held-Out Test `V2` (`ALL`, `--frozen-config`) | `--dataset v2 --baseline ALL --split test --ai-mode live --frozen-config ...` | `0` | Live Gemini Free Tier (`$0.00`) | `0` errors, **`0` retries**; `A` DecF1=`0.2500`, FPR=`0.2500`; `B/C/D_NO_CARDS/D` DecF1=`1.0000`, DecFPR=`0.0000`; `D` PatR@5=`1.0000` (`run-20261128-092634-v2-all-test-live`) | `PASS_LIVE` |
| M1.4 Held-Out Test `V1` (`ALL`, `--frozen-config`) | `--dataset v1 --baseline ALL --split test --ai-mode live --frozen-config ...` | `0` | Live Gemini Free Tier (`$0.00`) | `0` errors, **`0` retries**; `A` DecF1=`0.8387`, FPR=`0.5000`; `B` `1.0000`; `C` `1.0000` (PatR@5=`0.9667`); `D_NO_CARDS` DecF1=`1.0000`/PessF1=`0.9831`; `D` DecF1=`0.9836`/PessF1=`0.9836`/FPR=`0.0833`/PatR@5=`1.0000`/Quote=`1.0000` (`run-20261128-093502-v1-all-test-live`) | `PASS_LIVE` |

---

## 1B. Kết quả Kiểm thử Task 0 & M2 (`ScamGraph Protect` Text-First, `2026-11-28`)

| Hạng mục | Lệnh thực thi | Exit Code | Môi trường | Kết quả thực tế | Trạng thái |
|---|---|---|---|---|---|
| Task 0 Docker Compose Defaults | `docker compose config -q` | `0` | Local CLI | Gemini Free Tier defaults hợp lệ trong `.env.example`, `docker-compose.yml`, `appsettings.json`, `README.md` (`d0ce716`) | `PASS` |
| Backend Build + Real PG Regression (`+ T22`) | `dotnet build ScamGraph.sln` + `REQUIRE_POSTGRES_TESTS=true` `dotnet test ScamGraph.sln --no-build` | `0` | `.NET 10.0.404`, PG `17.12`, `vector=0.8.7` | **`0 Warning(s), 0 Error(s)`**; **`21/21` unit + `13/13` integration (`0` failed, `0` skipped)**; `T22` xác minh `Features` on/off & ẩn `extraction`/`entities`/`similarity`/`patternId`/`versionId` khỏi Reporter | `PASS` |
| Frontend Unit Tests & TS Build | `npm --prefix src/scamgraph-web run test && npm --prefix src/scamgraph-web run build` | `0` | Vitest `3.2.7`, Vite `6.4.6`, `tsc -b` | **`9/9` passed** (`StatusBadges` 3 + `ProtectPage` 6: consent gate, >4000 chars, suspicious UI + no `%`, hard negative, failed retry, 429/reset abort); `tsc -b && vite build` `0` errors | `PASS` |
| Playwright E2E (`V4` + `V5` Desktop & Mobile) | `npm --prefix src/scamgraph-web run test:e2e` (built SPA trên `127.0.0.1:5095`) | `0` | Headless MS Edge (`AI__Mode=mock`) | **`3/3` passed (`5.6s`)**: `scamgraph-v4.spec.ts` (`3.6s`), `scamgraph-v5.spec.ts` desktop (`3.9s`: `/protect`, Pattern Card loop, hard negative, reset) & mobile `390x844` (`757ms`: `overflow <= 2`, `insufficient_information` + `suspicious`); screenshots trong `docs/screenshots/` | `PASS_MOCK` |
| Live Docker + Gemini `/protect` Smoke | `docker compose up --build -d api` (`API_PORT=8088`) + 2-call Playwright live check + HTTP session check | `0` | PG `17.12` + `gemini-3.5-flash-lite` + `gemini-embedding-001` | `/health/live=200`, `/health/ready=200`, `session.aiMode="live"`, `features.protectEnabled=true` (`M3-M5=false`); 2 kịch bản live (`suspicious` + hard negative `no_clear_indicators`), `leakedFields=[]`, screenshot [`v5-protect-live-gemini.png`](./screenshots/v5-protect-live-gemini.png) | `PASS_LIVE` |

---

## 1C. Kết quả Kiểm thử M2.1 (`ScamGraph Protect Consumer UX Redesign`, `2026-11-28`)

| Hạng mục | Lệnh thực thi | Exit Code | Chế độ AI | Kết quả thực tế | Trạng thái |
|---|---|---|---|---|---|
| Frontend Unit Tests & TS Build (`M2.1`) | `npm --prefix src/scamgraph-web run test && npm --prefix src/scamgraph-web run build` | `0` | Mock Unit (Vitest) | **`9/9` passed** (`StatusBadges` 3 + `ProtectPage.test.tsx` 6: Demo menu + analyst switch, consent/4000-char, 3-state `Input→Analyzing→Result`, zero jargon, 4 outcomes, 503 retry, History drawer, revoked citation, workspace reset); `tsc -b && vite build` `0` errors | `PASS_MOCK` |
| Playwright E2E (`V4` + `V5` 6-Viewport QA) | `npm --prefix src/scamgraph-web run test:e2e` (`127.0.0.1:5095`) | `0` | `AI__Mode=mock` (Edge) | **`3/3` passed (`10.0s`)**: `scamgraph-v4.spec.ts` (`4.8s`), `scamgraph-v5.spec.ts` desktop flow (`7.7s`: 4 outcomes gồm `503` timeout card, Pattern Card approve & `"Thủ đoạn tương tự"`, History drawer, Demo menu, Reset) & 6-viewport sweep (`320×568`..`1440×900`, `0` overflow, header không chồng chữ); bộ ảnh tại [`docs/screenshots/v5-ux/`](./screenshots/v5-ux/) | `PASS_MOCK` |
| Live Docker Rebuild & Gemini `/protect` Smoke (`M2.1`) | `API_PORT=8088 docker compose up --build -d api` + 2-call Playwright live check | `0` | **`AI__Mode=live`** (Gemini Free Tier + PG `17.12`) | `sessionAiMode="live"`, `features.protectEnabled=true` (`M3-M5=false`), `2` kịch bản live (`suspicious` → *"Khoan chuyển tiền!"* & thông báo ngân hàng → *"Chưa thấy dấu hiệu rõ ràng"* kèm cảnh báo không đảm bảo an toàn), `leakedFields=[]`; ảnh tại [`11-live-gemini-suspicious-viewport.png`](./screenshots/v5-ux/11-live-gemini-suspicious-viewport.png) | `PASS_LIVE` |
| M2.1 Visual & UX Acceptance Gate (`G2.1`) | Đối chiếu 14 tiêu chí nghiệm thu tại [`docs/V5_UX_REDESIGN_SPEC.md`](./V5_UX_REDESIGN_SPEC.md) + M2.1.1 (`b9d4554`) | `0` | — | Owner phê duyệt thiết kế M2.1; M2.1.1 (`10/10` Vitest, `3/3` Playwright) sửa provenance & state consistency | `PASS` |

*(Ghi chú: Video hành trình `.webm` không ghi trực tiếp được do thiếu binary `ffmpeg` trong cache `ms-playwright` cục bộ; thay bằng ảnh chụp viewport + full-page đầy đủ các trạng thái và độ phân giải 320–1440px.)*

---

## 1D. Kết quả Kiểm thử M3 (`Emerging Scam Discovery`, `2026-11-28`)

| Hạng mục | Lệnh thực thi | Exit Code | Chế độ AI | Kết quả thực tế | Trạng thái |
|---|---|---|---|---|---|
| Backend Build + EF Core Migration (`AddDiscoveryCandidates`) | `dotnet build ScamGraph.sln` + `dotnet-ef migrations add/script --idempotent` | `0` | — | **`0 Warning(s), 0 Error(s)`**; migration `20261128130642_AddDiscoveryCandidates` chỉ bổ sung `discovery_candidates` & `discovery_candidate_reports` | `PASS` |
| Unit + Integration + Real PG 17 Race Matrix | `REQUIRE_POSTGRES_TESTS=true` + `TEST_POSTGRES_CONNECTION` `dotnet test ScamGraph.sln` | `0` | `mock` + **Real PostgreSQL `17.12` + `pgvector`** | **`25/25` Unit + `16/16` Integration (`0` failed, `0` skipped — `4/4` real PostgreSQL suites)**: complete-link clustering, RBAC/CSRF/isolation, `T22` `DiscoveryEnabled=true`, V4→V5 migration upgrade, atomic rollback (`InjectTransactionFailureForTesting`), concurrent `create-draft` & `dismiss` vs `create-draft` races, scan vs reset race, closed-loop RAG | `PASS` |
| Frontend Vitest + TypeScript Build | `npm --prefix src/scamgraph-web run test && npm --prefix src/scamgraph-web run build` | `0` | Mock Unit (Vitest) | **`14/14` passed** (`StatusBadges` 3 + `ProtectPage` 7 + `DiscoveryPage` 4); `tsc -b && vite build` `0` errors | `PASS_MOCK` |
| Playwright E2E (`V4` + `V5` Protect + `V5` M3 Discovery) | `npm --prefix src/scamgraph-web run test:e2e` (`127.0.0.1:5095`) | `0` | `AI__Mode=mock` (Edge) | **`4/4` passed (`10.0s`)**: `scamgraph-v4.spec.ts` (`3.5s`), `scamgraph-v5.spec.ts` Protect desktop (`5.9s`), 6-viewport mobile/responsive (`1.1s`), và M3 Discovery flow (`2.1s`: `/discovery` trống → 4 báo cáo → scan → tạo bản nháp → duyệt → `/protect` RAG match) | `PASS_MOCK` |
| Live Docker + Gemini Free Tier M3 Demo | `API_PORT=8088 docker compose up --build -d api` + `live-m3-demo.mjs` | `0` | **`AI__Mode=live`** (`gemini-3.5-flash-lite` + `gemini-embedding-001`, 1536 dims) | 5 báo cáo live (3 nhiệm vụ CTV + 1 công an + 1 ngân hàng) → `cohesiveClusterCount=1`, `newCandidateCount=1`, `cohesion=0.8033`, `meanSimilarity=0.8102`, `coverageStatus=no_active_cards` → tạo & duyệt `PAT-001` → `/protect` nhận biến thể mới (*"Thủ đoạn tương tự"*); chi tiết & ảnh tại [`docs/V5_DISCOVERY_REPORT.md`](./V5_DISCOVERY_REPORT.md) | `PASS_LIVE` |

---

## 1E. Kết quả Kiểm thử M3.1 (`6830ad9`) & M4 (`Fraud Intelligence Workspace`, `2026-11-28`)

| Hạng mục | Lệnh thực thi | Exit Code | Chế độ AI | Kết quả thực tế | Trạng thái |
|---|---|---|---|---|---|
| Backend Unit + Integration + Real PostgreSQL 17 (`M3.1` + `M4`) | `REQUIRE_POSTGRES_TESTS=true` + `TEST_POSTGRES_CONNECTION` `dotnet test ScamGraph.sln -m:1 --no-restore` | `0` | `mock` + **Real PostgreSQL `17.12` + `pgvector`** | **`25/25` Unit + `19/19` Integration (`0` failed, `0` skipped — 6/6 real PostgreSQL suites)**: M3.1 reset-during-draft & member-reanalysis races, `T22` `DashboardEnabled=true`, M4 `DashboardIntegrationTests` (cấp báo cáo, `RepeatableRead` snapshot, `unknownAssessmentReports`, `discoveryStaleExcluded`, RBAC 403, flag 404, zero raw text leak, `0` quota) | `PASS` |
| Frontend Vitest + TypeScript Build | `npm --prefix src/scamgraph-web run test && npm --prefix src/scamgraph-web run build` | `0` | Mock Unit (Vitest) | **`17/17` passed** (`StatusBadges` 3 + `ProtectPage` 7 + `DiscoveryPage` 4 + `DashboardPage` 3); `tsc -b && vite build` `0` lỗi | `PASS_MOCK` |
| Playwright E2E (`V4` + `V5` M2/M3/M4) | `npm --prefix src/scamgraph-web run test:e2e` (`127.0.0.1:5095`, `ASPNETCORE_ENVIRONMENT=Testing`) | `0` | `AI__Mode=mock` (Edge) | **`5/5` passed (`12.4s`)**: `scamgraph-v4.spec.ts` + 4 luồng `scamgraph-v5.spec.ts` (Protect desktop, 6 viewport responsive, Discovery, Workspace empty→populated→filter→mobile drawer) | `PASS_MOCK` |
| Live Docker + Gemini Free Tier M4 Workspace Demo | `node scripts/reproduce-m4-workspace-demo.mjs` (`127.0.0.1:8088`) | `0` | **`AI__Mode=live`** (`gemini-3.5-flash-lite` + `gemini-embedding-001`, 1536 dims) | `emptyOverview` (`0/0/0/0`) → 6 báo cáo + Discovery scan (`cohesion=0.79`) + `PAT-001` active + `PAT-002` draft → `populatedOverview` (`7` tổng, `6` phân tích, `5` đáng ngờ, `1` không rõ dấu hiệu, `1` chờ phân tích, `1` thẻ hiệu lực, `1` bản nháp, `1` liên kết bằng chứng, `discoveryStaleExcluded=1`); 7 ảnh tại `docs/screenshots/v5-workspace/` & [`docs/V5_WORKSPACE_REPORT.md`](./V5_WORKSPACE_REPORT.md) | `PASS_LIVE` |

---

## 1F. Kết quả Chuẩn bị M1.5 Staging Hardening (`M1.5A–M1.5D` & `M1.5F`, `2026-11-29`)

| Hạng mục | Lệnh thực thi | Exit Code | Chế độ AI | Kết quả thực tế | Trạng thái |
|---|---|---|---|---|---|
| Staging Readiness + Proxy + Attempt Budget + Real PG TTL (`StagingReadinessIntegrationTests`) | `REQUIRE_POSTGRES_TESTS=true` `dotnet test ScamGraph.sln -m:1 --no-build` | `0` | `mock` + HTTP Stub + **Real PostgreSQL `17.12` + `pgvector`** | **`25/25` Unit + `23/23` Integration (`0` failed, `0` skipped — 7/7 real PG suites)**: `ProxyTrustBoundary` (`LoopbackOnly`/`Render`, chặn spoof, HTTPS cookie, cô lập IP), `ProviderAttemptBudget` (`GlobalDailyProviderAttemptLimit=3`, HTTP `429`), `ProductionGuards` (`503` khi `SqliteFallback`, lỗi nhanh khi dev password), `Postgres_ExpiredWorkspaceCleanup` (xóa sạch workspace quá hạn, giữ nguyên workspace active + `global_quota_counters`, `/health/ready` kiểm `vector` extension + migration) | `PASS` |
| Frontend Vitest + Vite Build + Playwright E2E (`V4` + `V5`) | `npm test && npm run build` + `test:e2e` (`127.0.0.1:5095`) | `0` | `AI__Mode=mock` (Edge) | **`17/17` Vitest** (`0` build errors) + **`5/5` Playwright E2E (`13.3s`)** | `PASS_MOCK` |
| 512 MB Production Docker Container + Local Staging Smoke Rehearsal | `docker run --memory=512m` + `ALLOW_HTTP_LOCAL=true node scripts/staging-live-smoke.mjs` | `0` | `AI__Mode=live` (`0` AI calls) | Ready sau **`3507 ms`**, tiêu thụ **`65.17 MiB / 512 MiB` (`12.73%`)**, SPA bundle `0` secret leak, CSRF `403`, RBAC `403`, isolation `404`, `/dashboard/overview` & `/discovery/scan` `200` (`PASS_STAGING_SMOKE`) | `PASS` *(Local Docker)* |

---

## 1G. Kết quả Kiểm thử Public HTTPS Staging (`M1.5F` & `M1.5G`, `https://scamgraph-v5.onrender.com`, `2026-11-29`)

| Hạng mục | Lệnh / URL | Exit Code | Chế độ AI | Kết quả Thực tế | Trạng thái |
|---|---|---|---|---|---|
| Public Health & Readiness + Zero-AI External Smoke (`M1.5F`) | `STAGING_URL=https://scamgraph-v5.onrender.com RUN_LIVE_ANALYZE=false node scripts/staging-live-smoke.mjs` | `0` | **`AI__Mode=live`** (`0` AI calls) | `/health/live` `200` (`622–638 ms`), `/health/ready` `200` (`107–278 ms`), JS bundle `0` secret leak, `sg_session`/`sg_csrf` `Secure; HttpOnly/non-HttpOnly; SameSite=Lax`, CSRF `403`, RBAC `403`, cross-workspace `404` (`WS-265B72`/`WS-AAB007`), `/dashboard/overview` & `/discovery/scan` `200` ([`v5-staging-smoke.sanitized.json`](./evidence/v5-staging-smoke.sanitized.json)) | **`PASS_LIVE`** |
| External Live E2E (`M1.5G`: Protect + Discovery + Draft/Approve/Match/Revoke + Mobile + Render IP `429`) | `STAGING_URL=https://scamgraph-v5.onrender.com node scripts/external-live-acceptance.mjs` + HTTP `429` probe | `0` *(luồng chính `WS-FA940F` + `429` probe)* | **`AI__Mode=live`** (`gemini-3.5-flash-lite` + `gemini-embedding-001`) | `WS-FA940F`: Protect `Khoan chuyển tiền!` (`allGrounded=true`, `leakedKeys=[]`) → 3 báo cáo + Discovery scan (`0` AI) → `PAT-001` draft (`activeCards=0`) → Approve `PAT-001 v1` → biến thể mới RAG `matched` (`"Thủ đoạn tương tự"`) → Revoke (`activeCards=0`, lịch sử giữ `cardCurrentStatus=revoked`) + Mobile `390×844` (`overflow <= 2px`) + Proxy Client-IP `429 WORKSPACE_CREATE_RATE_LIMIT`; 8 ảnh tại `docs/screenshots/v5-staging/` & [`V5_STAGING_DEPLOYMENT_REPORT.md`](./V5_STAGING_DEPLOYMENT_REPORT.md) | **`PASS_LIVE`** |

---

## 2. Ma trận Kiểm thử V5 (`V5-R01` – `V5-L02` theo `IMPLEMENT_V5.md` §13)

| ID | Nhóm | Trạng thái hiện tại | Ghi chú / Bằng chứng |
|---|---|---|---|
| `V5-R01` | Build & V4 regression | `PASS` (`0` warnings) | `25/25` unit + `19/19` integration (`0` skipped) + `17/17` Vitest + `5/5` Playwright E2E (`scamgraph-v4.spec.ts` PASS) + Docker build. |
| `V5-R02` | V4 API/DTO backward compatibility | `PASS` | `SessionInfo.Features` mang tính bổ sung (`nullable`), toàn bộ endpoint & luồng `/report`/`/investigation`/`/patterns` giữ nguyên 100%. |
| `V5-R03` | Real PostgreSQL migration, V1→V2 supersede & race matrix | `PASS` | `R04_R05`, `M1_1`, `M1_4`, `M3_1`, `DashboardIntegrationTests` trên PostgreSQL `17.12` + `pgvector 0.8.7`. |
| `V5-R04` | Vector exact search parity & invalid vector guards | `PASS` | `pgvector 0.8.7` `<=>` sai số `< 1e-5`. |
| `V5-S03` | Global quota persisted across restart/reset on real PG | `PASS` | Xác minh trực tiếp trên `M1_1`. |
| `V5-E01` – `V5-E04` | Frozen config enforcement, paired ablation & live `A/B/C/D_NO_CARDS/D` | **`PASS_LIVE`** | Hoàn tất 4 lượt chạy chính thức (`V2/V1` val & test) với `--frozen-config`, báo cáo tại [`docs/V5_BENCHMARK_REPORT.md`](./V5_BENCHMARK_REPORT.md). |
| `V5-P01` – `V5-P05` | M2 ScamGraph Protect (feature flags, Reporter projection privacy, 4 outcomes, abort/reset, mobile + a11y + live Gemini) | **`PASS` / `PASS_LIVE`** | `T22` PG/API (`Features` + zero analyst-field leaks), `7/7` `ProtectPage.test.tsx`, `2/2` `scamgraph-v5.spec.ts` (`390x844` overflow `<=2`), và live Gemini 2-case smoke (`PASS_LIVE`). |
| `V5-D01` – `V5-D14` | M3 Emerging Scam Discovery + M3.1 concurrency hardening | **`PASS` / `PASS_LIVE`** | `25/25` unit, M3 + M3.1 real PostgreSQL race tests (`0` skipped), `4/4` `DiscoveryPage.test.tsx`, Playwright E2E, Live Gemini demo ([`V5_DISCOVERY_REPORT.md`](./V5_DISCOVERY_REPORT.md)). |
| `V5-W01` – `V5-W02` | M4 Fraud Intelligence Workspace (`GET /api/v1/dashboard/overview`, `RepeatableRead`, RBAC, zero AI calls, Analyst Sidebar/Drawer) | **`PASS` / `PASS_LIVE`** | `DashboardIntegrationTests` (SQLite + PG 17 thật), `3/3` `DashboardPage.test.tsx`, Playwright E2E, Live Gemini Docker + 7 screenshots ([`V5_WORKSPACE_REPORT.md`](./V5_WORKSPACE_REPORT.md)). |
| `V5-I01` – `V5-I05` | M5 Optional Multimodal Image | `NOT_RUN` | Tùy chọn (`OPTIONAL`). |
| `V5-L01` – `V5-L02` | Public HTTPS External E2E | **`CONDITIONALLY_ACCEPTED`** | Đã chạy qua `https://scamgraph-v5.onrender.com` (`M1.5F` zero-AI smoke + `M1.5G` live Protect/RAG/Revoke/Mobile/429); các bổ sung `M6.0` (trạng thái `BLOCKED_BY_QUOTA`/`NOT_RUN`, kiểm chứng Discovery & RAG exclusion sau revoke trên public) sẽ đóng tại M6 Chặng 4. |
| `V5-M6-S1` | M6 Chặng 1: Hybrid Provider + Pacing + `EvalRunner` + Local Docker Live E2E | **`PASS_LIVE`** | `30/30` Unit + `23/23` real PG Integration (`0` skipped) + `17/17` Vitest + `5/5` Playwright V4+V5 E2E + 6-op Hybrid `--live-smoke` ([`m6-stage1-hybrid-live-smoke.json`](./evidence/m6-stage1-hybrid-live-smoke.json)) + 8-report Docker Hybrid E2E ([`m6-stage1-local-docker-e2e.sanitized.json`](./evidence/m6-stage1-local-docker-e2e.sanitized.json): `0` retry, `0%` schema fail, Discovery `1` cụm 3/3 sạch, pre-revoke `matched` → post-revoke `no_match`). |
| `V5-M6-S2` | M6 Chặng 2: Stage 2A Hardening + Discovery V5 (`36`+`60`) + Prevention V5 (`20`+`40` `ALL`) | **`CLOSED_WITH_QUOTA_CHECKPOINT`** | `31/31` Unit + `16/16` SQLite Integration (`7` PG suites skipped vì Docker Desktop tắt lúc chốt; trước đó `23/23` PASS sau Stage 2A); Discovery V5 **100%** ([`V5_DISCOVERY_EVALUATION_REPORT.md`](./V5_DISCOVERY_EVALUATION_REPORT.md)); Prevention Validation `ALL` **100%** + Held-Out Test checkpoint `A/B/C` 40/40, `D_NO_CARDS` 34/40 (`D` & Stability dừng sạch tại `1gw.gwai.cloud` `HTTP 429` theo chỉ đạo Chủ dự án, [`V5_EVALUATION_REPORT.md`](./V5_EVALUATION_REPORT.md)). |

---

## 3. Kết quả Kiểm thử M6 Chặng 1 — Hybrid AI Pipeline (`2026-11-29`)

| Hạng mục | Lệnh thực thi | Chế độ AI | Kết quả Thực tế | Trạng thái |
|---|---|---|---|---|
| Build & Regression Suite (`Unit` + `Real PostgreSQL 17`) | `dotnet build ScamGraph.sln -m:1` + `REQUIRE_POSTGRES_TESTS=true dotnet test ScamGraph.sln -m:1 --no-build` | `mock` + HTTP Stub + **PG `17.12`** | `0 Warning(s), 0 Error(s)`; **`30/30` Unit + `23/23` Integration (`0` skipped)**: bổ sung kiểm thử cô lập API key chéo miền (`AI_CREDENTIAL_MISSING`, zero leak khi `403`), các lỗi Anthropic (`refusal` `422`, `429` retry, timeout, invalid schema, ungrounded quote stripping), tách pacing Chat/Embedding, trần lượt gọi theo kênh, hash LF-normalized, bảo toàn hash V4 và từ chối `--resume-dir` sai mode/baseline. | **`PASS`** |
| Frontend Unit + Vite Build + Playwright E2E (`V4` + `V5`) | `npm --prefix src/scamgraph-web run test && build && test:e2e` (`127.0.0.1:5095`) | `AI__Mode=mock` | **`17/17` Vitest** (`0` build errors) + **`5/5` Playwright E2E (`20.0s`)**. | **`PASS_MOCK`** |
| `EvalRunner --live-smoke` (6 thao tác Hybrid) | `dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj --no-build -- --live-smoke --out docs/evidence/m6-stage1-hybrid-live-smoke.json` | **`live` Hybrid** (`gemini-3.8-flash` qua `1gw.gwai.cloud/v1` + `gemini-embedding-001` Google) | Exit `0`, **`PASS_LIVE`**, `0` retry, `embedDelayMs=1000`: `extract` (`7,499 ms`), `report_embed` (`725 ms`, `1536` dims, `norm=0.700135`), `assess_no_rag` (`11,829 ms`), `pattern_draft` (`17,384 ms`), `approval_embed` (`625 ms`, `norm=0.698738`), `assess_with_rag` (`9,040 ms`, `citedCount=1`); tổng `26,073` prompt / `16,026` completion tokens (`4` Chat + `2` Embed calls). | **`PASS_LIVE`** |
| Local Docker Hybrid Live E2E (`8` báo cáo + Discovery + Revoke exclusion) | `node scripts/reproduce-m6-hybrid-e2e.mjs` (`127.0.0.1:8088`, `WS-B57AB3`) | **`live` Hybrid** (`AI__TimeoutSeconds=60`, `AI__MinEmbeddingSpacingMs=1000`) | Cohort `6` báo cáo (`3` task scam `suspicious`, `1` benign hard negative `no_clear_indicators`, `1` insufficient `insufficient_information`, `1` delivery control `suspicious`) → Discovery scan (`265 ms`, `0` AI) gom **đúng `1` cụm `3/3` task scam** (`cohesion=0.8470`, `meanSimilarity=0.8683`, **0** nhiễu đối chứng) → draft từ `discovery_candidate` (`activeCards=0`) → Approve `PAT-001 v1` → Variant #1 RAG **`matched`** (`active`) → Revoke (`activeCards=0`, lịch sử giữ `revoked`) → Variant #2 (sau revoke) **`no_match`, `citationsCount=0`**. Telemetry DB (`n=8`): **P50=`25,446 ms`, P95=`28,421 ms`**, `66,591` prompt / `54,111` completion tokens, **`0` retry, `0%` structured output failure, `100%` grounded quotes**. | **`PASS_LIVE`** |


---

## 4. Kết quả Kiểm thử & Thực nghiệm M6 Chặng 2 (`2026-11-29` – `2026-12-03`)

| Hạng mục | Lệnh / Artifact | Chế độ AI | Kết quả Thực tế | Trạng thái |
|---|---|---|---|---|
| Build & Regression Tests (Post-Stage 2) | `dotnet build ScamGraph.sln -m:1 -nr:false && dotnet test ScamGraph.sln -m:1 --no-build` | `mock` + HTTP Stub (SQLite) | `0 Warning(s), 0 Error(s)`; **`31/31` Unit (`0` failed, `0` skipped)** (gồm HTTP `302` redirect-blocked & V5 EvalRunner contracts) + **`16/16` SQLite/API Integration (`0` failed)**; `7` real-PG suites skipped do Docker Desktop tắt ở phiên chốt (không có thay đổi DB/SQL từ lần `23/23` PG PASS trước đó). Frontend (`src/scamgraph-web`) không sửa đổi trong Chặng 2. | **`PASS`** *(PG skipped — Docker off)* |
| Prevention V5 Validation `ALL` (`20×5` + Pilot `VAL-01..05` + Support Cache) | `evaluation/results_v5/run-20261129-113106-v5-all-validation-live/metrics.json` | **`live` Hybrid** (`gemini-3.8-flash` + `gemini-embedding-001`) | `A` FPR=`0.1429` (`TP=0/FN=11`); `B` DecF1=`1.0000`, PessF1=`0.9524`, `Err=0`; `C` DecF1=`1.0000`, PatR@5=`1.0000`, `Err=1` (`408`); `D_NO_CARDS` DecF1=`1.0000`, `Err=1` (`InvalidOperationException`); `D` DecF1=`1.0000`, CondPatR@5=`1.0000`, QuoteExistence=`0.9796`, `riskChangedCount=0` vs `D_NO_CARDS`. | **`PASS_LIVE`** (`100%`) |
| Discovery V5 Validation (`36` báo cáo) | `evaluation/results_v5/disc-v5-20261129-132544-validation-live/discovery_metrics.json` | **`live` Hybrid** (`0` scan AI calls) | Cold-Start (`0.78`): **`4/4` cụm** (`PairF1=0.6047`, `Purity=0.8667`, `BenignFalse=0`, `80 ms`); Populated KB (`0.65`): `KnownSuppression=1.0000`, **`NovelRecall=0.0000`** (calibration mismatch trên `gemini-embedding-001`); Repeat & Invalid-vector guards: `PASS`. | **`PASS_LIVE`** (`100%`) |
| Discovery V5 Held-Out Test (`60` báo cáo, `--frozen-config`) | `evaluation/results_v5/disc-v5-20261129-134253-test-live/discovery_metrics.json` | **`live` Hybrid** (`0` scan AI calls) | Cold-Start (`0.78`): **`7/8` cụm** (**`5/5` novel families!**, `PairF1=0.7586`, `Purity=0.8833`, **`BenignFalse=0`**, `117 ms`); Populated KB (`0.65`): `KnownSuppression=1.0000`, **`NovelRecall=0.0000`** (tái lập y hệt Validation); Repeat & Invalid-vector guards: `PASS`. | **`PASS_LIVE`** (`100%`) |
| Prevention V5 Held-Out Test `ALL` (`40` mẫu, `--frozen-config`) | `evaluation/results_v5/run-20261129-141605-v5-all-test-live/checkpoint_outcomes.jsonl` | **`live` Hybrid** | `A` (`40/40`, F1=`0.2308`, FPR=`0.1765`), `B` (`40/40`, DecF1=`1.0000`, PessF1=`0.9474`, FPR=`0.0000`, `Err=2`), `C` (`40/40`, DecF1=`1.0000`, PatR@5=`0.8571`/Cond `1.0000`, `Err=3`), `D_NO_CARDS` (`34/40` prefix, DecF1=`1.0000`, FPR=`0.0000`, `Err=4`), `D` (`0/40`). Dừng sạch `QUOTA_STOP` (`3` lỗi `HTTP 429` liên tiếp trên `1gw.gwai.cloud`); Chủ dự án xác nhận chốt Chặng 2 không gọi thêm Chat API. | **`INCOMPLETE_QUOTA_EXHAUSTED`** (~85% checkpoint) |
| Stability V5 (`12` mẫu × Run 2 & 3) | `evaluation/runner/StabilityEvalRunner.cs` | — | Chặn bởi cùng giới hạn `HTTP 429` trên `1gw.gwai.cloud`; sau đó chuyển **`DEFERRED_BY_OWNER`** theo Product Completion Mode. | **`DEFERRED_BY_OWNER`** |

---

## 5. Kết quả Kiểm thử Product Completion Mode (`2026-12-03`)

Xem tổng hợp đầy đủ và bảng bằng chứng tại [`docs/V5_PRODUCT_COMPLETION_REPORT.md`](./V5_PRODUCT_COMPLETION_REPORT.md):
- `dotnet list ScamGraph.sln package --vulnerable` → **`0` vulnerable packages**.
- `dotnet test ScamGraph.sln -m:1` (SQLite mode; PG host Docker unavailable → `BLOCKED` cục bộ) → **`34/34` Unit PASSED (`0` failed, `0` skipped)** + **`18/18` Integration PASSED (`7` PG tests skipped)**.
- `npm --prefix src/scamgraph-web run test && build && test:e2e` → **`17/17` Vitest** + **`7/7` Playwright E2E (`16.6s`)** (gồm V4 frozen, Guided Demo V5, M5 Image Upload/Review, `390×844` mobile zero overflow).
- Live Gemini Rehearsal (`scripts/v5-final-public-acceptance.mjs` trên `127.0.0.1:5095` với Google Gemini Free Tier `gemini-3.5-flash-lite` + `gemini-embedding-001`) → **`PASS` (6/6 nhóm checks)**: `docs/evidence/v5-local-live-acceptance.sanitized.json` + 8 ảnh `docs/screenshots/v5-final/`.
- Render public deploy mới (`render.yaml`) hiện **`BLOCKED_ON_OWNER_PUSH`** chờ Chủ dự án chạy `git push origin upgrade/scamgraph-v5`.
