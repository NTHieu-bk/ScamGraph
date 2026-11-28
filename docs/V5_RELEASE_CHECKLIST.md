# ScamGraph V5 — Release & Gate Checklist (`V5_RELEASE_CHECKLIST.md`)

Updated: `2026-11-28T15:15:00Z` (UTC)  
Current Branch: `upgrade/scamgraph-v5`  
Release Readiness Verdict: **`BLOCKED`** — **M1 (`M1.0`–`M1.4` + Task 0)**, **M2**, **M2.1 + M2.1.1 (`b9d4554`)**, **M3 + M3.1 (`b188f75`, `6830ad9`)**, và **M4 (*Fraud Intelligence Workspace* + Analyst Layout Redesign)** đều đã đạt **`PASS` / `PASS_LIVE`**; **`G1`** vẫn giữ nguyên **`BLOCKED`** duy nhất vì **`M1.5` (Staging HTTPS công khai & External E2E)** chưa triển khai lên cloud công khai.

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
| **M1.5** | Staging HTTPS Deployment Prep & External E2E | `BLOCKED` (Doc Prep `PASS`) | Đã hoàn tất tài liệu chuẩn bị [`docs/V5_STAGING_HOSTING_PLAN.md`](./V5_STAGING_HOSTING_PLAN.md) (không bật billing/cloud); chờ chủ dự án chọn hosting để deploy HTTPS & chạy External E2E. |
| **M2** | ScamGraph Protect (text-first, mobile-first, feature flags) | **`PASS` / `PASS_LIVE`** | `21/21` unit + `13/13` integration (real PG + `T22`), `9/9` Vitest, `3/3` Playwright E2E, live Docker/Gemini `/protect` smoke. |
| **M2.1 + M2.1.1** | Consumer UX Redesign & Protect correctness fixes (`b9d4554`) | **`PASS` / `PASS_LIVE`** | Owner phê duyệt thiết kế M2.1; M2.1.1 sửa historical provenance (`active`/`superseded`/`revoked`), draft vs history isolation, failed redaction safety & neutral entity separation; `10/10` Vitest + `3/3` Playwright. |
| **M3 + M3.1** | Emerging Scam Discovery (`b188f75`) & concurrency hardening (`6830ad9`) | **`PASS` / `PASS_LIVE`** | `25/25` unit + real PostgreSQL lock/reset/reanalysis/replay tests (`0` skipped) + Live Gemini demo; đối chứng tại [`docs/V5_DISCOVERY_REPORT.md`](./V5_DISCOVERY_REPORT.md). |
| **M4** | Fraud Intelligence Workspace (`/workspace`, Analyst Sidebar/Drawer, Discovery UX polish) | **`PASS` / `PASS_LIVE`** | `25/25` unit + `19/19` integration (`0` skipped, 6 PG suites) + `17/17` Vitest + `5/5` Playwright + Live Gemini Docker demo; đối chứng tại [`docs/V5_WORKSPACE_REPORT.md`](./V5_WORKSPACE_REPORT.md). |

---

## 2. V5 Release Gates (`G0` – `G7`)

| Gate | Scope | Mapping V4 | Trạng thái | Bằng chứng / Blocker hiện tại |
|---|---|---|---|---|
| **G0** | M0 Inventory, baseline commands, diff plan | `R0` | `PASS` | Owner phê duyệt (`7e708a5`). |
| **G1** | M1 Live AI + PostgreSQL + V4 Eval + Staging HTTPS | `R1`, `R2`, `R3`, `R4` | `BLOCKED` | **R1, R2, R3: `PASS_LIVE`** (PostgreSQL 17 thật + Live Gemini + Full Benchmark V1/V2). **R4 (Staging HTTPS & External E2E): `NOT_RUN`** — đề xuất cụ thể tại [`docs/V5_STAGING_HOSTING_PLAN.md`](./V5_STAGING_HOSTING_PLAN.md). |
| **G2** | M2 ScamGraph Protect (text-first) + V4 regression | — | **`PASS`** | Triển khai & kiểm thử hoàn tất; toàn bộ unit, PG integration, Playwright V4/V5 và live Gemini smoke đều đạt. |
| **G2.1** | M2.1 Consumer UX Redesign + M2.1.1 correctness fixes | — | **`PASS`** | Owner duyệt thiết kế M2.1; hoàn tất M2.1.1 (`b9d4554`). |
| **G3** | M3 Emerging Scam Discovery + M3.1 PG lock/replay hardening | — | **`PASS`** | M3 (`b188f75`) + M3.1 (`6830ad9`), [`docs/V5_DISCOVERY_REPORT.md`](./V5_DISCOVERY_REPORT.md). |
| **G4** | M4 Fraud Intelligence Workspace dashboard + Analyst layout | — | **`PASS`** | `25/25` unit, `19/19` PG integration, `17/17` Vitest, `5/5` Playwright, Live Gemini Docker demo ([`docs/V5_WORKSPACE_REPORT.md`](./V5_WORKSPACE_REPORT.md)). |
| **G5** | M5 Optional Multimodal Image input | — | `OPTIONAL / NOT_RUN` | Tùy chọn. |
| **G6** | M6 V5 Evaluation, security, accessibility, E2E | `R3` | `NOT_RUN` | Phụ thuộc M3–M4. |
| **G7** | M7 Public HTTPS release, clean source ZIP, PDF/Slide/Video, owner sign-off | `R4`, `R5` | `BLOCKED` | Phụ thuộc G1, G3, G4, G6. |

---

## 3. Quyết định Chủ dự án cần chốt bước tiếp theo

- [x] **M2.1 & M2.1.1:** Đã phê duyệt M2.1 UX và hoàn tất M2.1.1 (`b9d4554`).
- [x] **M3 & M3.1 + M4:** Đã hoàn tất M3.1 (`6830ad9`) và M4 (*Fraud Intelligence Workspace* + Analyst layout) tại [`docs/V5_WORKSPACE_REPORT.md`](./V5_WORKSPACE_REPORT.md).
- [ ] **Review M4 & Phê duyệt phương án Hosting M1.5 (Staging HTTPS công khai):** Chọn cấu hình trong [`docs/V5_STAGING_HOSTING_PLAN.md`](./V5_STAGING_HOSTING_PLAN.md) (khuyến nghị `\$0`: **Render Free Web + Neon Free Postgres 17 `pgvector`**, hoặc **Fly.io `sin --ha=false` + Neon Free Postgres** nếu muốn always-on) để deploy HTTPS công khai, chạy `scripts/staging-live-smoke.mjs` + External E2E và đóng Gate **`G1`**, sau đó chuyển sang **M6 (V5 Evaluation & Security/A11y Audit)**.
