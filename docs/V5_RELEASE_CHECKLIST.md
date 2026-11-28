# ScamGraph V5 — Release & Gate Checklist (`V5_RELEASE_CHECKLIST.md`)

Updated: `2026-11-28T05:45:18Z` (UTC)  
Release Readiness Verdict: **`BLOCKED`** (M0 offline baseline verified; M1–M7 pending credentials, PostgreSQL/pgvector, implementation, live benchmark, and public HTTPS hosting).

> Giữ nguyên lịch sử V4 trong [`docs/RELEASE_CHECKLIST.md`](./RELEASE_CHECKLIST.md).

---

## 1. V5 Release Gates (`G0` – `G7`)

| Gate | Scope | Mapping V4 | Trạng thái | Bằng chứng / Blocker hiện tại |
|---|---|---|---|---|
| **G0** | M0 Inventory, baseline commands, diff plan | `R0` | `PASS` (Chờ owner duyệt để sang M1/M2) | `IMPLEMENT_V5.md`, `docs/V5_IMPLEMENTATION_PLAN.md`, `docs/V5_TEST_REPORT.md`, `docs/V5_IMPLEMENTATION_LOG.md`; `.NET 10.0.404` + Node `v24.14.1` build/test offline sạch. |
| **G1** | M1 Live OpenAI + PostgreSQL thật + Staging HTTPS + V4 Eval live | `R1`, `R2`, `R3`, `R4` | `BLOCKED` | Thiếu `AI__ApiKey` trong `.env`, thiếu PostgreSQL 17 + `pgvector` thật (Docker Desktop chưa cài/chạy hoặc DB cloud), và chưa có host HTTPS được duyệt. |
| **G2** | M2 ScamGraph Protect (text-first) + V4 regression | — | `NOT_RUN` | Chưa triển khai M2. |
| **G3** | M3 Emerging Scam Discovery + atomic draft + PG races | — | `NOT_RUN` | Chưa triển khai M3. |
| **G4** | M4 Fraud Intelligence Workspace dashboard | — | `NOT_RUN` | Chưa triển khai M4. |
| **G5** | M5 Optional Multimodal Image input | — | `OPTIONAL / NOT_RUN` | Có thể `DEFERRED` nếu không đủ thời gian hoặc chưa vượt privacy/live checks. |
| **G6** | M6 Frozen live evaluation, security, accessibility, E2E | `R3` | `NOT_RUN` | Phụ thuộc M1–M4 và live credentials. |
| **G7** | M7 Public HTTPS release, clean source ZIP, PDF/Slide/Video, owner sign-off | `R4`, `R5` | `BLOCKED` | Phụ thuộc G1, G2, G3, G4, G6. |

---

## 2. Hành động Chủ dự án cần làm để mở khóa M1 (`G1`)

- [ ] Mở tệp `.env` (đã được tạo cục bộ và nằm trong `.gitignore`) và điền `AI__ApiKey=<OPENAI_API_KEY>`.
- [ ] Cung cấp môi trường PostgreSQL 17 + `pgvector` (cài/bật **Docker Desktop** trên Windows, hoặc cấp connection string tới database test riêng trên cloud có `pgvector`).
- [ ] Chọn và phê duyệt nền tảng hosting HTTPS (ví dụ: Railway, Render, Fly.io, hoặc VPS + Caddy/Nginx) cho staging/public deployment.
- [ ] Xác nhận có tạo nhánh Git `upgrade/scamgraph-v5` và thứ tự triển khai tiếp theo (M1 ngay, hay làm song song M2 offline trước).
