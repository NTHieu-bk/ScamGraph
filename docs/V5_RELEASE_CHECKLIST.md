# ScamGraph V5 — Release & Gate Checklist (`V5_RELEASE_CHECKLIST.md`)

Updated: `2026-11-28T06:02:00Z` (UTC)  
Current Branch / Commit: `upgrade/scamgraph-v5` (`385e314`, branched from `main` `7e708a5`)  
Release Readiness Verdict: **`BLOCKED`** (M0 `PASS`, M1.0 `PASS`, M1.2 `PASS`; M1.1 blocked on manual Docker Desktop GUI start; M1.3–M1.4 blocked on `AI__ApiKey` in `.env`; M1.5 pending hosting approval).

> Giữ nguyên lịch sử V4 trong [`docs/RELEASE_CHECKLIST.md`](./RELEASE_CHECKLIST.md).

---

## 1. M1 Sub-Milestones Status

| Sub-Milestone | Scope | Trạng thái | Commit / Bằng chứng / Blocker |
|---|---|---|---|
| **M1.0** | Git checkpoint (`upgrade/scamgraph-v5`, clean `.env`) | `PASS` | Nhánh `upgrade/scamgraph-v5` từ `7e708a5`; `main` nguyên vẹn; `.env` bị bỏ qua bởi `.gitignore`. |
| **M1.1** | Docker & PostgreSQL 17 + `pgvector` thật | `BLOCKED` | Đã hoàn tất config/code (`8614ec7`: `127.0.0.1:5432:5432`, `POSTGRES_PASSWORD` placeholder, `[PostgresFact]` test gate + full PG suite). **Blocker:** Docker Desktop `4.99.0` cần mở thủ công từ Windows Start Menu/GUI để bật `dockerDesktopLinuxEngine`. |
| **M1.2** | Dependency Security Audit | `PASS` | Commit `385e314`: vá `SQLitePCLRaw.lib.e_sqlite3 2.1.14` → **0 NuGet vulnerabilities**, `0 Warning(s)`. `npm audit --omit=dev` = **0 runtime vulnerabilities** (3 dev-only advisories trên `vitest@3.2.7` đã đánh giá và ghi nhận). |
| **M1.3** | Live AI Foundation (`AI__Mode=live`, `--live-smoke`, local E2E) | `BLOCKED` | Chờ mở Docker Desktop + chủ dự án điền `AI__ApiKey` vào `.env`. |
| **M1.4** | V4 Live Benchmark (`v1` & `v2`, `A/B/C/D_NO_CARDS/D`) | `BLOCKED` | Chờ `AI__ApiKey` trong `.env`. |
| **M1.5** | Staging HTTPS Preparation | `NOT_RUN` | Chờ hoàn tất local live foundation (M1.1 + M1.3 + M1.4) và phê duyệt hosting. |

---

## 2. V5 Release Gates (`G0` – `G7`)

| Gate | Scope | Mapping V4 | Trạng thái | Bằng chứng / Blocker hiện tại |
|---|---|---|---|---|
| **G0** | M0 Inventory, baseline commands, diff plan | `R0` | `PASS` | Đã được owner phê duyệt; checkpoint commit `7e708a5`. |
| **G1** | M1 Live OpenAI + PostgreSQL thật + Staging HTTPS + V4 Eval live | `R1`, `R2`, `R3`, `R4` | `BLOCKED` | M1.0 & M1.2 `PASS`; chờ mở Docker Desktop GUI (M1.1), điền `AI__ApiKey` vào `.env` (M1.3–M1.4), và staging HTTPS (M1.5). |
| **G2** | M2 ScamGraph Protect (text-first) + V4 regression | — | `NOT_RUN` | Dừng chờ hoàn tất M1 theo quyết định owner. |
| **G3** | M3 Emerging Scam Discovery + atomic draft + PG races | — | `NOT_RUN` | Chưa triển khai. |
| **G4** | M4 Fraud Intelligence Workspace dashboard | — | `NOT_RUN` | Chưa triển khai. |
| **G5** | M5 Optional Multimodal Image input | — | `OPTIONAL / NOT_RUN` | Tùy chọn. |
| **G6** | M6 Frozen live evaluation, security, accessibility, E2E | `R3` | `NOT_RUN` | Phụ thuộc M1–M4. |
| **G7** | M7 Public HTTPS release, clean source ZIP, PDF/Slide/Video, owner sign-off | `R4`, `R5` | `BLOCKED` | Phụ thuộc G1, G2, G3, G4, G6. |

---

## 3. Hành động Chủ dự án cần làm ngay để mở khóa M1.1 & M1.3

- [ ] **Mở Docker Desktop** từ Windows Start Menu (đã cài sẵn bản `4.99.0` tại `%LOCALAPPDATA%\Programs\DockerDesktop\Docker Desktop.exe`) và đợi biểu tượng khay hệ thống báo **Engine running** (WSL 2 Linux Engine).
- [ ] **Điền `AI__ApiKey`** trực tiếp vào tệp `.env` cục bộ (`d:\ScamGraph\.env`) — không gửi key lên chat.
- [ ] Báo lại sau khi 2 mục trên sẵn sàng để tiếp tục ngay phần chạy **PostgreSQL 17 + `pgvector` thật (`M1.1`)**, **Live AI Foundation (`M1.3`)**, và **V4 Live Benchmark (`M1.4`)**.
