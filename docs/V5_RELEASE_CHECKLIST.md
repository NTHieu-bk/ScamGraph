# ScamGraph V5 — Release & Gate Checklist (`V5_RELEASE_CHECKLIST.md`)

Updated: `2026-12-03T16:02:00Z` (UTC)  
Current Branch: `upgrade/scamgraph-v5`  
Release Readiness Verdict: **`READY_FOR_OWNER_DEPLOY`** *(Đã đóng toàn bộ lỗi Native Multimodal privacy, Guided Demo fail-closed/provenance, legacy Vision lockdown, `38/38` Unit + `27/27` real PostgreSQL 17 + `26/26` Vitest + Linux Docker `200`, và chuẩn bị staging sạch `prepare-clean-submission.mjs`; gateway `1gw.gwai.cloud` với alias **`gemini-4-hydrogen`** đã **PASS** smoke multimodal **`200`** & **`5/5`** dấu hiệu chỉ có trong ảnh; [`render.yaml`](../render.yaml) đã cập nhật sang Hybrid `gemini-4-hydrogen` + `gemini-embedding-001`; còn Owner push & xác nhận ENV/ngân sách trên Render + chạy `CONFIRM_LIVE_ACCEPTANCE=true` & đóng gói M7. Chi tiết tại [`V5_PRODUCT_COMPLETION_REPORT.md`](./V5_PRODUCT_COMPLETION_REPORT.md))*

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
| **G5** | M5 Multimodal Image Intelligence MVP (`SkiaSharp` + OCR + review bắt buộc) | — | **`PASS_LOCAL_LIVE`** | `ProductCompletionIntegrationTests`, Playwright M5 E2E (`7/7`), `m5-vision-smoke.sanitized.json`, live Gemini OCR (`294` chars) + Protect (`v5-local-live-acceptance.sanitized.json`); chờ Render deploy từ `git push` của Owner. |
| **G6** | Product Completion Verification + Security + Benchmarks (`DEFERRED_BY_OWNER`) | `R3` | **`PASS_PRODUCT_SCOPE`** | Option A+ (`0.75`/`complete-link-v2`), Guided Demo 15 mẫu (`0` AI), `34/34` unit, `18/18` SQLite integration (`7` PG skipped do Docker host tắt), `17/17` Vitest, `7/7` Playwright E2E, `0` secret hits, `0` NuGet CVEs; nghiên cứu học thuật giữ `DEFERRED_BY_OWNER` theo chỉ đạo Chủ dự án. |
| **G7** | Public HTTPS rollout + clean `git archive` + PDF/Slide/Video M7 | `R4`, `R5` | **`BLOCKED`** *(Chờ Owner `git push` & M7 media)* | Chờ Owner chạy `git push origin upgrade/scamgraph-v5`, chạy `scripts/v5-final-public-acceptance.mjs` trên `https://scamgraph-v5.onrender.com`, và đóng gói 1-page A4 PDF / <=10 Slide / <=3m MP4 / clean ZIP. |

---

## 3. Quyết định Chủ dự án cần chốt bước tiếp theo

- [x] **M1.5E–M1.5G (Public HTTPS Staging — `G1 = CONDITIONALLY_ACCEPTED`):** Đã deploy `https://scamgraph-v5.onrender.com` trên Render Free + Neon PG 17 (`\$0`).
- [x] **M6 Chặng 1 & Chặng 2 (`PASS_LIVE` & `CLOSED_WITH_QUOTA_CHECKPOINT`):** Hybrid Provider verified, Discovery V5 (`36` val + `60` test), Prevention Validation `ALL` + Held-Out Test checkpoint; phần benchmark dư thừa chuyển `DEFERRED_BY_OWNER` theo chỉ đạo Product Completion Mode.
- [x] **Product Completion Mode (Core Fixes + Guided Demo + M5 Image MVP + Live Gemini Rehearsal + Contest Docs):** Đã hoàn thiện, kiểm thử và commit sạch trên `upgrade/scamgraph-v5` ([`V5_PRODUCT_COMPLETION_REPORT.md`](./V5_PRODUCT_COMPLETION_REPORT.md)).
- [ ] **Hành động của Chủ dự án để đóng `G7`:** Chạy `git push origin upgrade/scamgraph-v5` → kiểm chứng live qua `scripts/v5-final-public-acceptance.mjs` → xuất PDF 1 trang A4 (`V5_PUBLIC_DEMO_GUIDE.md`), Slide ≤ 10 trang, Video ≤ 3 phút và `git archive` mã nguồn.
