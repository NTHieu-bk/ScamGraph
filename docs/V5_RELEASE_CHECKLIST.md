# ScamGraph V5 — Release & Gate Checklist (`V5_RELEASE_CHECKLIST.md`)

Updated: `2026-12-03T10:35:00Z` (UTC)  
Current Branch: `upgrade/scamgraph-v5`  
Release Readiness Verdict: **`BLOCKED`** *(Chủ dự án **chấp thuận có điều kiện** bản public staging `G1 = CONDITIONALLY_ACCEPTED`; **M6 Chặng 1** `PASS_LIVE`; **M6 Chặng 2** đã chốt báo cáo Discovery 100% + Prevention Validation 100% + Held-Out Test checkpoint ~85% và dừng sạch tại `HTTP 429` trên `1gw.gwai.cloud` theo quyết định Chủ dự án; giữ **`G6 = IN_PROGRESS`** và **`G7 = BLOCKED`**)*

> Giữ nguyên lịch sử V4 trong [`docs/RELEASE_CHECKLIST.md`](./RELEASE_CHECKLIST.md).

---

## 1. M1 Sub-Milestones Status

| Sub-Milestone | Scope | Trạng thái | Bằng chứng / Ghi chú |
|---|---|---|---|
| **M1.0** | Git checkpoint (`upgrade/scamgraph-v5`, clean `.env`) | `PASS` | Nhánh từ `7e708a5`; `REAL_SECRET_IN_HISTORY=False`; `.env` ignored. |
| **M1.1 + Task 6** | Docker & PostgreSQL 17 + `pgvector` + V1→V2 race closure | `PASS` | Commits `8614ec7`, `2b2ebcd`, `eec09ec`: `PostgreSQL 17.12`, `vector=0.8.7`, `21/21` unit + `12/12` integration (`0` skipped). |
| **M1.2** | Dependency Security Audit | `PASS` | Commit `385e314`: **0 NuGet vulnerabilities**, `0 Warning(s)`, `npm audit --omit=dev` = **0 runtime vulnerabilities**. |
| **M1.3** | Live AI Foundation (`AI__Mode=live`, `--live-smoke`, full E2E, Gemini errors) | **`PASS_LIVE`** | `gemini-3.5-flash-lite` + `gemini-embedding-001` (`1536` dims): `live-smoke-20261128-063814.json`, 10-step Docker live E2E, Gemini error contracts & live `404` check. |
| **M1.4** | Full V4 Live Benchmark (`V2` & `V1`, validation → freeze → held-out test) | **`PASS_LIVE`** | 4 lượt chạy `ALL` hoàn tất `0` lỗi (`$0.00`), đối chứng đầy đủ tại [`docs/V5_BENCHMARK_REPORT.md`](./V5_BENCHMARK_REPORT.md). |
| **M1.5** | Staging HTTPS Deployment (`https://scamgraph-v5.onrender.com`, Neon PG 17 + Render Free + External E2E) | **`CONDITIONALLY_ACCEPTED`** | Deploy `80ca587` trên Render Free + Neon PG 17 (`\$0`). Chủ dự án chấp thuận triển khai public staging và mở M6; các tồn đọng M6.0 (phân biệt `PASS/FAIL/BLOCKED_BY_QUOTA/NOT_RUN`, kiểm chứng Discovery cluster & RAG exclusion sau revoke trên public) sẽ đóng tại M6 Chặng 4 ([`docs/V5_STAGING_DEPLOYMENT_REPORT.md`](./V5_STAGING_DEPLOYMENT_REPORT.md)). |
| **M2** | ScamGraph Protect (text-first, mobile-first, feature flags) | **`PASS` / `PASS_LIVE`** | `21/21` unit + `13/13` integration (real PG + `T22`), `9/9` Vitest, `3/3` Playwright E2E, live Docker/Gemini `/protect` smoke. |
| **M2.1 + M2.1.1** | Consumer UX Redesign & Protect correctness fixes (`b9d4554`) | **`PASS` / `PASS_LIVE`** | Owner phê duyệt thiết kế M2.1; M2.1.1 sửa historical provenance (`active`/`superseded`/`revoked`), draft vs history isolation, failed redaction safety & neutral entity separation; `10/10` Vitest + `3/3` Playwright. |
| **M3 + M3.1** | Emerging Scam Discovery (`b188f75`) & concurrency hardening (`6830ad9`) | **`PASS` / `PASS_LIVE`** | `25/25` unit + real PostgreSQL lock/reset/reanalysis/replay tests (`0` skipped) + Live Gemini demo; đối chứng tại [`docs/V5_DISCOVERY_REPORT.md`](./V5_DISCOVERY_REPORT.md). |
| **M4** | Fraud Intelligence Workspace (`/workspace`, Analyst Sidebar/Drawer, Discovery UX polish) | **`PASS` / `PASS_LIVE`** | `25/25` unit + `19/19` integration (`0` skipped, 6 PG suites) + `17/17` Vitest + `5/5` Playwright + Live Gemini Docker demo; đối chứng tại [`docs/V5_WORKSPACE_REPORT.md`](./V5_WORKSPACE_REPORT.md). |

---

## 2. V5 Release Gates (`G0` – `G7`)

| Gate | Scope | Mapping V4 | Trạng thái | Bằng chứng / Blocker hiện tại |
|---|---|---|---|---|
| **G0** | M0 Inventory, baseline commands, diff plan | `R0` | `PASS` | Owner phê duyệt (`7e708a5`). |
| **G1** | M1 Live AI + PostgreSQL + V4 Eval + Staging HTTPS | `R1`, `R2`, `R3`, `R4` | **`CONDITIONALLY_ACCEPTED`** *(Chờ đóng M6.0 ở Chặng 4)* | **R1, R2, R3: `PASS_LIVE`** (PG 17 + Gemini + V1/V2 benchmark); **R4 (`https://scamgraph-v5.onrender.com`)**: được Chủ dự án chấp thuận có điều kiện (`v5-staging-smoke` PASS, `WS-FA940F` Protect/RAG/Revoke đạt), còn đóng `M6.0` ở Chặng 4 [`docs/V5_STAGING_DEPLOYMENT_REPORT.md`](./V5_STAGING_DEPLOYMENT_REPORT.md). |
| **G2** | M2 ScamGraph Protect (text-first) + V4 regression | — | **`PASS`** | Triển khai & kiểm thử hoàn tất; toàn bộ unit, PG integration, Playwright V4/V5 và live Gemini smoke đều đạt. |
| **G2.1** | M2.1 Consumer UX Redesign + M2.1.1 correctness fixes | — | **`PASS`** | Owner duyệt thiết kế M2.1; hoàn tất M2.1.1 (`b9d4554`). |
| **G3** | M3 Emerging Scam Discovery + M3.1 PG lock/replay hardening | — | **`PASS`** | M3 (`b188f75`) + M3.1 (`6830ad9`), [`docs/V5_DISCOVERY_REPORT.md`](./V5_DISCOVERY_REPORT.md). |
| **G4** | M4 Fraud Intelligence Workspace dashboard + Analyst layout | — | **`PASS`** | `25/25` unit, `19/19` PG integration, `17/17` Vitest, `5/5` Playwright, Live Gemini Docker demo ([`docs/V5_WORKSPACE_REPORT.md`](./V5_WORKSPACE_REPORT.md)). |
| **G5** | M5 Optional Multimodal Image input | — | `OPTIONAL / NOT_RUN` | Tùy chọn. |
| **G6** | M6 V5 Evaluation, security, accessibility, E2E | `R3` | `IN_PROGRESS` *(Chặng 1: **`PASS_LIVE`**, Chặng 2: **CLOSED_WITH_QUOTA_CHECKPOINT**)* | **Chặng 1 PASS_LIVE**; **Chặng 2** hoàn tất Stage 2A hardening, Discovery V5 (`36` val + `60` test = **100%**), Prevention Validation `ALL` (`20×5` = **100%**), và Held-Out Test checkpoint (`A/B/C` 40/40, `D_NO_CARDS` 34/40; `D` và Stability dừng sạch tại gateway `HTTP 429` theo quyết định không gọi thêm Chat API của Chủ dự án). Báo cáo tại [`V5_DISCOVERY_EVALUATION_REPORT.md`](./V5_DISCOVERY_EVALUATION_REPORT.md) & [`V5_EVALUATION_REPORT.md`](./V5_EVALUATION_REPORT.md). Chờ Owner review để chuyển Chặng 3. |
| **G7** | M7 Public HTTPS release, clean source ZIP, PDF/Slide/Video, owner sign-off | `R4`, `R5` | `BLOCKED` | Phụ thuộc đóng hoàn toàn G1 (`M6.0`) và G6. |

---

## 3. Quyết định Chủ dự án cần chốt bước tiếp theo

- [x] **M1.5E–M1.5G (Public HTTPS Staging — `G1 = CONDITIONALLY_ACCEPTED`):** Đã deploy `https://scamgraph-v5.onrender.com` trên Render Free + Neon PG 17 (`\$0`) và mở khóa **M6 Chặng 1**.
- [x] **M6 Chặng 1 (`PASS_LIVE`):** Xác minh kiến trúc **Hybrid Provider** (`gemini-3.8-flash` qua `AnthropicMessages` + `gemini-embedding-001` với `1,000 ms` pacing), tách pacing & ngân sách Chat/Embedding, cô lập khóa chéo miền, nâng cấp `EvalRunner` + đóng backlog M1.4, và kiểm chứng 6-op `--live-smoke` + 8-báo cáo Docker E2E (`m6-stage1-hybrid-live-smoke.json`, `m6-stage1-local-docker-e2e.sanitized.json`).
- [x] **M6 Chặng 2 (`CLOSED_WITH_QUOTA_CHECKPOINT`):** Hoàn tất Stage 2A hardening (no-redirect, SChannel `.WaitAsync`, accurate attempt accounting, `v5.2` manifest, `V5_HYBRID_PROVIDER_REPORT.md`), Discovery V5 100% (`36` val + `60` test — phát hiện calibration quan trọng về `PatternCoverageThreshold = 0.65` trên `gemini-embedding-001`), Prevention Validation `ALL` 100%, và Held-Out Test checkpoint (`A/B/C` 40/40, `D_NO_CARDS` 34/40; dừng sạch tại `1gw.gwai.cloud` `HTTP 429` theo chỉ đạo không gọi thêm Chat API).
- [ ] **Chờ phê duyệt Chủ dự án trước khi chuyển M6 Chặng 3:** Review [`V5_DISCOVERY_EVALUATION_REPORT.md`](./V5_DISCOVERY_EVALUATION_REPORT.md) & [`V5_EVALUATION_REPORT.md`](./V5_EVALUATION_REPORT.md) và phê duyệt chuyển sang Chặng 3 (Judge Guided Onboarding + sửa `<title>` UI + tùy chọn xử lý `InvalidOperationException` / hiệu chỉnh `PatternCoverageThreshold` nếu được duyệt).
