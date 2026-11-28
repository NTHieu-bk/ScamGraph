# ScamGraph V5 — Release & Gate Checklist (`V5_RELEASE_CHECKLIST.md`)

Updated: `2026-11-28T10:09:00Z` (UTC)  
Current Branch: `upgrade/scamgraph-v5` (`eec09ec`+)  
Release Readiness Verdict: **`BLOCKED`** — Toàn bộ nền tảng local M1 (**`M1.0`, `M1.1`, `M1.2`, `M1.3`, `M1.4` + Task 6**) đã đạt **`PASS` / `PASS_LIVE`** với chi phí **`$0.00`**; **`G1`** giữ nguyên **`BLOCKED`** duy nhất vì **`M1.5` (Staging HTTPS công khai & External E2E)** chờ quyết định hosting từ chủ dự án.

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
| **M1.5** | Staging HTTPS Deployment & External E2E | `NOT_RUN` (`BLOCKED`) | Chờ chủ dự án phê duyệt phương án hosting HTTPS (Railway / Render / Fly.io / VPS + Caddy). |

---

## 2. V5 Release Gates (`G0` – `G7`)

| Gate | Scope | Mapping V4 | Trạng thái | Bằng chứng / Blocker hiện tại |
|---|---|---|---|---|
| **G0** | M0 Inventory, baseline commands, diff plan | `R0` | `PASS` | Owner phê duyệt (`7e708a5`). |
| **G1** | M1 Live AI + PostgreSQL + V4 Eval + Staging HTTPS | `R1`, `R2`, `R3`, `R4` | `BLOCKED` | **R1, R2, R3: `PASS_LIVE`** (PostgreSQL 17 thật + Live Gemini + Full Benchmark V1/V2). **R4 (Staging HTTPS & External E2E): `NOT_RUN`** chờ quyết định hosting M1.5. |
| **G2** | M2 ScamGraph Protect (text-first) + V4 regression | — | `NOT_RUN` | Sẵn sàng triển khai ngay khi owner phê duyệt. |
| **G3** | M3 Emerging Scam Discovery + atomic draft + PG races | — | `NOT_RUN` | Chưa triển khai. |
| **G4** | M4 Fraud Intelligence Workspace dashboard | — | `NOT_RUN` | Chưa triển khai. |
| **G5** | M5 Optional Multimodal Image input | — | `OPTIONAL / NOT_RUN` | Tùy chọn. |
| **G6** | M6 V5 Evaluation, security, accessibility, E2E | `R3` | `NOT_RUN` | Phụ thuộc M2–M4. |
| **G7** | M7 Public HTTPS release, clean source ZIP, PDF/Slide/Video, owner sign-off | `R4`, `R5` | `BLOCKED` | Phụ thuộc G1, G2, G3, G4, G6. |

---

## 3. Quyết định Chủ dự án cần chốt bước tiếp theo

- [ ] **Duyệt kết quả M1.4 & [`docs/V5_BENCHMARK_REPORT.md`](./V5_BENCHMARK_REPORT.md).**
- [ ] **Chọn bước tiếp theo:**
  1. **M1.5 (Staging HTTPS):** Chọn nền tảng hosting có Docker + PostgreSQL `pgvector` để đưa bản hiện tại lên HTTPS công khai và đóng trọn vẹn Gate **G1**, **hoặc**
  2. **Mở triển khai M2 (*ScamGraph Protect* text-first)** ngay trên nhánh `upgrade/scamgraph-v5` (vẫn giữ `G1` là `BLOCKED` cho tới khi deploy HTTPS ở M1.5/M7).
