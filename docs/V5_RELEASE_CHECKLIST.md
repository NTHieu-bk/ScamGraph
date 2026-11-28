# ScamGraph V5 — Release & Gate Checklist (`V5_RELEASE_CHECKLIST.md`)

Updated: `2026-11-28T06:46:30Z` (UTC)  
Current Branch: `upgrade/scamgraph-v5` (branched from `main` `7e708a5`)  
Release Readiness Verdict: **`BLOCKED`** (M0, M1.0, M1.1, M1.2, **M1.3 `PASS_LIVE`**; M1.4 pilot `PASS_LIVE`, full benchmark awaiting owner approval; M1.5 staging HTTPS pending approval).

> Giữ nguyên lịch sử V4 trong [`docs/RELEASE_CHECKLIST.md`](./RELEASE_CHECKLIST.md).

---

## 1. M1 Sub-Milestones Status

| Sub-Milestone | Scope | Trạng thái | Commit / Bằng chứng / Blocker |
|---|---|---|---|
| **M1.0** | Git checkpoint (`upgrade/scamgraph-v5`, clean `.env`) | `PASS` | Nhánh `upgrade/scamgraph-v5` từ `7e708a5`; `REAL_SK_IN_HISTORY=False`; `.env` bị bỏ qua bởi `.gitignore`. |
| **M1.1** | Docker & PostgreSQL 17 + `pgvector` thật | `PASS` | Commits `8614ec7`, `2b2ebcd`: Docker `29.9.3`, PostgreSQL `17.12` + `pgvector 0.8.7`, loopback `127.0.0.1:5432`, `19/19` unit + `11/11` integration (`0` skipped). |
| **M1.2** | Dependency Security Audit | `PASS` | Commit `385e314`: **0 NuGet vulnerabilities**, `0 Warning(s)`, `npm audit --omit=dev` = **0 runtime vulnerabilities**. |
| **M1.3** | Live AI Foundation (`AI__Mode=live`, `--live-smoke`, full E2E) | **`PASS_LIVE`** | Live Gemini Free Tier (`gemini-3.5-flash-lite` + `gemini-embedding-001` 1536-dim): `live-smoke-20261128-063814.json` (5/5 ops `PASS_LIVE`), Docker stack `/health/live` & `/health/ready` `200 OK`, đủ 10 bước live E2E + hard negative + insufficient info + provider failure (`503 AI_UPSTREAM_429`). |
| **M1.4** | V4 Live Benchmark (`v1` & `v2`, `A/B/C/D_NO_CARDS/D`) | `IN_PROGRESS` | Pilot `v2 validation` (`D_NO_CARDS` vs `D`) `PASS_LIVE` (`run-20261128-064452-v2-d-validation-live`, `0` errors, `DecidedF1=1.0000`, `PatRecall@5=1.0000`, \$0.00). **Chờ owner duyệt kế hoạch chạy full benchmark & khóa `AI__ChatModel=gemini-3.5-flash-lite`.** |
| **M1.5** | Staging HTTPS Preparation | `NOT_RUN` | Chờ xong full M1.4 và quyết định hosting từ owner. |

---

## 2. V5 Release Gates (`G0` – `G7`)

| Gate | Scope | Mapping V4 | Trạng thái | Bằng chứng / Blocker hiện tại |
|---|---|---|---|---|
| **G0** | M0 Inventory, baseline commands, diff plan | `R0` | `PASS` | Owner phê duyệt; checkpoint `7e708a5`. |
| **G1** | M1 Live AI + PostgreSQL thật + Staging HTTPS + V4 Eval live | `R1`, `R2`, `R3`, `R4` | `BLOCKED` | **R1/R2 (Real PG + Live AI Foundation): `PASS_LIVE`**. **R3 (Full Benchmark): `IN_PROGRESS`** (pilot xong, chờ duyệt chạy full). **R4 (Staging HTTPS): `NOT_RUN`**. |
| **G2** | M2 ScamGraph Protect (text-first) + V4 regression | — | `NOT_RUN` | Dừng chờ M1 theo chỉ đạo owner. |
| **G3** | M3 Emerging Scam Discovery + atomic draft + PG races | — | `NOT_RUN` | Chưa triển khai. |
| **G4** | M4 Fraud Intelligence Workspace dashboard | — | `NOT_RUN` | Chưa triển khai. |
| **G5** | M5 Optional Multimodal Image input | — | `OPTIONAL / NOT_RUN` | Tùy chọn. |
| **G6** | M6 Frozen live evaluation, security, accessibility, E2E | `R3` | `NOT_RUN` | Phụ thuộc M1–M4. |
| **G7** | M7 Public HTTPS release, clean source ZIP, PDF/Slide/Video, owner sign-off | `R4`, `R5` | `BLOCKED` | Phụ thuộc G1, G2, G3, G4, G6. |

---

## 3. Quyết định Chủ dự án cần duyệt để sang Full M1.4 & M1.5

- [ ] **Chốt model chạy M1.4 & Demo:** Khóa `AI__ChatModel=gemini-3.5-flash-lite` + `AI__EmbeddingModel=gemini-embedding-001` (`1536` dims) trong `.env` (thay cho `gemini-4-hydrogen` vốn bị `503`/`429` trên Free Tier).
- [ ] **Phê duyệt kế hoạch chạy Full M1.4 Benchmark** (chi phí **\$0.00** trên Gemini Free Tier; khuyến nghị thêm cờ giãn cách tùy chọn `--delay-ms` nhỏ ở runner hoặc chạy theo từng baseline để tránh burst `503`/`429` trên tập `v1` 100 mẫu).
- [ ] **Phê duyệt hướng chuẩn bị M1.5 Staging HTTPS** sau khi xong M1.4.
