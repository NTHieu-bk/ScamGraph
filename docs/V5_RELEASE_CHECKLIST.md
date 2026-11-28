# ScamGraph V5 — Release & Gate Checklist (`V5_RELEASE_CHECKLIST.md`)

Updated: `2026-11-28T06:21:00Z` (UTC)  
Current Branch / Commit: `upgrade/scamgraph-v5` (`2b2ebcd`+, branched from `main` `7e708a5`)  
Release Readiness Verdict: **`BLOCKED`** (M0, M1.0, M1.1, M1.2 `PASS`; M1.3 live inference & M1.4 pilot/benchmark `BLOCKED` on OpenAI account `credit_balance_exhausted`; M1.5 pending local live foundation & hosting approval).

> Giữ nguyên lịch sử V4 trong [`docs/RELEASE_CHECKLIST.md`](./RELEASE_CHECKLIST.md).

---

## 1. M1 Sub-Milestones Status

| Sub-Milestone | Scope | Trạng thái | Commit / Bằng chứng / Blocker |
|---|---|---|---|
| **M1.0** | Git checkpoint (`upgrade/scamgraph-v5`, clean `.env`) | `PASS` | Nhánh `upgrade/scamgraph-v5` từ `7e708a5`; `HISTORY_HAS_SK=False`; `.env` bị bỏ qua bởi `.gitignore`. |
| **M1.1** | Docker & PostgreSQL 17 + `pgvector` thật | `PASS` | Commits `8614ec7`, `2b2ebcd`: Docker `29.9.3`, PostgreSQL `17.12` + `pgvector 0.8.7`, loopback `127.0.0.1:5432`, `REQUIRE_POSTGRES_TESTS=true` đạt `19/19` unit + `11/11` integration (`0` skipped), đã vá 2 lỗi đồng thời/thứ tự `Superseded`. |
| **M1.2** | Dependency Security Audit | `PASS` | Commit `385e314`: **0 NuGet vulnerabilities**, `0 Warning(s)`, `npm audit --omit=dev` = **0 runtime vulnerabilities** (3 dev-only advisories trên `vitest@3.2.7` đã đánh giá). |
| **M1.3** | Live AI Foundation (`AI__Mode=live`, `--live-smoke`, local E2E) | `BLOCKED` | Docker live stack (`scamgraph-api` + `scamgraph-postgres`) build & khởi chạy `PASS` (`/health/live`=`200`, `/health/ready`=`200`, failure path `503 AI_UPSTREAM_429` + `failed` persistence verified). **Blocker:** OpenAI API trả `HTTP 429` (`insufficient_quota` / `credit_balance_exhausted`). |
| **M1.4** | V4 Live Benchmark (`v1` & `v2`, `A/B/C/D_NO_CARDS/D`) | `BLOCKED` | Đã hoàn tất phân tích runner & bảng ước tính chi phí (`v2 val` pilot ~`\$0.021`, full `v1+v2` ~`\$0.23`). Chờ nạp credit OpenAI + phê duyệt chi phí để chạy pilot và full benchmark. |
| **M1.5** | Staging HTTPS Preparation | `NOT_RUN` | Chờ hoàn tất local live foundation (M1.3 + M1.4) và phê duyệt hosting. |

---

## 2. V5 Release Gates (`G0` – `G7`)

| Gate | Scope | Mapping V4 | Trạng thái | Bằng chứng / Blocker hiện tại |
|---|---|---|---|---|
| **G0** | M0 Inventory, baseline commands, diff plan | `R0` | `PASS` | Owner phê duyệt; checkpoint `7e708a5`. |
| **G1** | M1 Live OpenAI + PostgreSQL thật + Staging HTTPS + V4 Eval live | `R1`, `R2`, `R3`, `R4` | `BLOCKED` | **R1/R2 (PostgreSQL thật): `PASS`** (`17.12` + `pgvector 0.8.7`). **R1/R3 (Live OpenAI): `BLOCKED`** (`credit_balance_exhausted`). **R4 (Staging HTTPS): `NOT_RUN`**. |
| **G2** | M2 ScamGraph Protect (text-first) + V4 regression | — | `NOT_RUN` | Dừng chờ M1 theo chỉ đạo owner. |
| **G3** | M3 Emerging Scam Discovery + atomic draft + PG races | — | `NOT_RUN` | Chưa triển khai. |
| **G4** | M4 Fraud Intelligence Workspace dashboard | — | `NOT_RUN` | Chưa triển khai. |
| **G5** | M5 Optional Multimodal Image input | — | `OPTIONAL / NOT_RUN` | Tùy chọn. |
| **G6** | M6 Frozen live evaluation, security, accessibility, E2E | `R3` | `NOT_RUN` | Phụ thuộc M1–M4. |
| **G7** | M7 Public HTTPS release, clean source ZIP, PDF/Slide/Video, owner sign-off | `R4`, `R5` | `BLOCKED` | Phụ thuộc G1, G2, G3, G4, G6. |

---

## 3. Hành động Chủ dự án cần làm ngay để mở khóa M1.3 & M1.4

- [ ] **Đóng tab `.env.example` trong editor** (tránh editor tự động lưu lại key vào file được Git theo dõi; hiện file đã được khôi phục sạch placeholder).
- [ ] **Nạp credit cho tài khoản OpenAI API** tại `https://platform.openai.com/settings/organization/billing/` (mức nạp tối thiểu \$5 dư dùng cho toàn bộ M1.3 + M1.4 ước tính ~\$0.23–\$0.50 + demo BGK), **hoặc** cấu hình một khóa OpenAI / OpenAI-compatible có sẵn credit vào tệp `.env` (`AI__BaseUrl`, `AI__ApiKey`, `AI__ChatModel`, `AI__EmbeddingModel`).
- [ ] **Phê duyệt kế hoạch & ước tính chi phí M1.4** (chạy pilot `v2 validation` trước ~\$0.021, rồi chạy full `v1` + `v2` ~\$0.23) sau khi tài khoản đã có credit.
