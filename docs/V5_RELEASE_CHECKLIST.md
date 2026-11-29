# ScamGraph V5 — Release & Gate Checklist (`V5_RELEASE_CHECKLIST.md`)

Updated: `2026-11-29T04:05:00Z` (UTC)  
Current Branch: `upgrade/scamgraph-v5`  
Release Readiness Verdict: **`BLOCKED`** — **M1.0–M1.4**, **M2**, **M2.1 + M2.1.1**, **M3 + M3.1**, **M4**, và phần chuẩn bị mã nguồn/bảo mật/blueprint cho **`M1.5` (`M1.5A–M1.5D` & `M1.5F`)** đều đã đạt kiểm thử; **`G1`** vẫn giữ nguyên **`BLOCKED`** duy nhất vì **`M1.5E` (Chủ dự án cấu hình Render Free + Neon Free)** và **`M1.5G` (External Live E2E qua URL HTTPS thật)** chưa hoàn tất.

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
| **M1.5** | Staging HTTPS Hardening (`M1.5A–M1.5D`, `M1.5F`) & External E2E (`M1.5E`, `M1.5G`) | `IN_PROGRESS` (`G1` vẫn `BLOCKED`) | `render.yaml`, attempt-budget `180`, Render proxy trust, PG TTL cleanup, `staging-live-smoke.mjs` & container `512 MB` (`65.17 MiB`, `23/23` PG integration PASS) đã sẵn sàng; chờ Chủ dự án hoàn tất `M1.5E` trên Neon + Render để chạy `M1.5G`. |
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

- [x] **M2.1, M2.1.1, M3, M3.1 & M4:** Đã hoàn tất & được Owner phê duyệt triển khai M1.5 trên **Render Free Web + Neon Free PostgreSQL 17 + Gemini Free Tier**.
- [x] **M1.5A–M1.5D & M1.5F:** Đã hoàn tất hardening quota/proxy/DB/TTL, tạo `render.yaml`, chuẩn hóa smoke + acceptance scripts và push nhánh `upgrade/scamgraph-v5`.
- [ ] **M1.5E (Owner action):** Tạo Neon Free project + Render Free Blueprint từ `upgrade/scamgraph-v5`, dán 3 biến bí mật (`ConnectionStrings__DefaultConnection`, `AI__ApiKey`, `Security__EntityHmacSecret`) trực tiếp trên Render Dashboard (không gửi secret qua chat) và cung cấp public HTTPS URL.
- [ ] **M1.5G–M1.5H (Sau khi có URL thật):** Chạy `staging-live-smoke.mjs` + `external-live-acceptance.mjs` từ public Internet, lập `V5_STAGING_DEPLOYMENT_REPORT.md` và cập nhật Gate **`G1 = PASS`**.
