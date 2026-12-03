# ScamGraph V5 — Implementation Plan & M0 Baseline (`V5_IMPLEMENTATION_PLAN.md`)

Updated: `2026-11-28`  
Authoritative Specification: [`IMPLEMENT_V5.md`](../IMPLEMENT_V5.md)  
Baseline Commit: `54f4a1c4a79b2a278110de2f55a9523a33d0a4e0` (branch `main`, synced with `origin/main`)

---

## 1. M0 Repository Delta & Environment Inventory

### 1.1. Delta vs `IMPLEMENT_V5.md` §1 Snapshot
| Hạng mục | Mô tả trong `IMPLEMENT_V5.md` §1 | Thực tế tại `d:\ScamGraph` | Nhận xét |
|---|---|---|---|
| Git commit | Comment commit `54f4a1c4a79b2a278110de2f55a9523a33d0a4e0` | Git repo thật trên nhánh `main`, `HEAD = 54f4a1c4a79b2a278110de2f55a9523a33d0a4e0` | Khớp hoàn toàn commit gốc. |
| `IMPLEMENT.md` SHA-256 | `709ec48151194d79829bfccc618fb81e18de7d3d64686535f8b950a9b40799a2` | `7bc03449de193f2b06d0f1f3a02ce0c5ff98f4b6ae508f1e9f56963e302a5960` | Khác biệt line-ending CRLF trên Windows checkout; không có chỉnh sửa nội dung. |
| Dataset manifests (`v1`, `v2`) | `manifest.json` (`100` mẫu: 30/25/45), `manifest_v2.json` (`30` mẫu: 10/8/12) | Xác minh tồn tại, `R15` split integrity + frozen hash test `PASS` | Không chồng lấn support/validation/test. |
| Tệp mới chưa commit | Chưa có tài liệu V5 | Đã thêm `IMPLEMENT_V5.md` và bộ tài liệu M0 dưới `docs/V5_*.md`; tạo `.env` untracked (đã xác minh `git check-ignore .env`) | Chưa thay đổi bất kỳ mã nguồn sản phẩm V4 nào. |

### 1.2. Môi trường máy cục bộ sau M0
- **.NET SDK:** `9.0.305` + **`10.0.404`** (vừa cài xong qua `winget` — đã mở khóa build/test `.NET 10` cục bộ).
- **Node / npm:** `v24.14.1` / `11.11.0`.
- **Docker Engine:** **BLOCKED** — `//./pipe/dockerDesktopLinuxEngine` không tồn tại; `C:\Program Files\Docker\Docker\Docker Desktop.exe` chưa cài.
- **`.env` cục bộ:** Đã tạo từ `.env.example` (nằm trong `.gitignore`), đã sinh `Security__EntityHmacSecret` ngẫu nhiên 32 byte; **`AI__ApiKey` và kết nối PostgreSQL thật vẫn chờ chủ dự án cung cấp**.
- **Cảnh báo phụ thuộc đã ghi nhận (chưa sửa trong M0):**
  - NuGet `NU1903`: `SQLitePCLRaw.lib.e_sqlite3 2.1.10` (`GHSA-2m69-gcr7-jv3q`, ảnh hưởng đường dẫn SQLite test/contingency; không dùng trên PostgreSQL Production).
  - npm audit: `3 vulnerabilities (1 moderate, 2 critical)` trong dev/build tree `src/scamgraph-web`.

---

## 2. Lộ trình Milestone chuẩn (`M0` – `M7` theo `IMPLEMENT_V5.md` §4)

| Milestone | Phạm vi | Phụ thuộc | Gate | Trạng thái |
|---|---|---|---|---|
| **M0** | Audit repo, đồng bộ spec, chạy baseline offline, ghi blockers | — | **G0** | `PASS` (Owner phê duyệt `7e708a5`) |
| **M1** | Live Gemini Free Tier + PostgreSQL 17 `pgvector` + V4 Eval live + Staging HTTPS | M0 | **G1** | **`CONDITIONALLY_ACCEPTED`** *(M1.0–M1.4 `PASS_LIVE`; M1.5 công khai tại `https://scamgraph-v5.onrender.com` được Chủ dự án chấp thuận có điều kiện, đóng tồn đọng M6.0 ở Chặng 4 [`V5_STAGING_DEPLOYMENT_REPORT.md`](./V5_STAGING_DEPLOYMENT_REPORT.md))* |
| **M2** | **ScamGraph Protect** (text-first mobile UI, feature flags, tái sử dụng API V4) | M0 *(Owner phê duyệt chạy trước M1.5)* | **G2** | **`PASS` / `PASS_LIVE`** (đã hoàn tất chức năng & xác minh unit, PG integration, Playwright V4+V5, và live Gemini smoke) |
| **M2.1** | **ScamGraph Protect — Consumer UX Redesign + M2.1.1 Fixes** (layout & theme tím `#6D28D9` tách biệt, 3-state `Input→Analyzing→Result`, Việt hóa chỉ dấu, History drawer, Demo menu, fix provenance/draft-redaction/entity separation) | M2 | **G2.1** | **`PASS` / `PASS_LIVE`** (Owner duyệt thiết kế & gộp commit M2.1.1 `b9d4554`) |
| **M3** | **Emerging Scam Discovery** (`complete-link-v1` clustering, `AddDiscoveryCandidates` migration, atomic draft linking, `/discovery` Analyst UI + M3.1 concurrency hardening `6830ad9`) | M2.1 | **G3** | **`PASS` / `PASS_LIVE`** (`25/25` unit, `17/17` PG integration tại `6830ad9`, `14/14` Vitest, `4/4` Playwright E2E, Live Gemini demo [`V5_DISCOVERY_REPORT.md`](./V5_DISCOVERY_REPORT.md)) |
| **M4** | **Fraud Intelligence Workspace** (`/workspace` dashboard 100% SQL + Analyst Sidebar/Drawer redesign + M1.5 hosting proposal) | M3 | **G4** | **`PASS` / `PASS_LIVE`** (`25/25` unit, `19/19` PG integration, `17/17` Vitest, `5/5` Playwright V4+V5 E2E, Live Gemini Docker [`V5_WORKSPACE_REPORT.md`](./V5_WORKSPACE_REPORT.md)) |
| **M5** | **Multimodal Screenshot Input** (SkiaSharp, `≤ 2 MiB`, gỡ EXIF, review bắt buộc) | M2–M4 | **G5** | **`PASS_LOCAL_LIVE`** *(chờ Owner push Render)* |
| **M6 / Product Completion** | Core fixes Option A+, Guided Demo 8 bước, Branding, Test suites, Live Gemini rehearsal; academic sweeps `DEFERRED_BY_OWNER` | M2–M5 | **G6** | **`PASS_PRODUCT_SCOPE`** *(chi tiết [`V5_PRODUCT_COMPLETION_REPORT.md`](./V5_PRODUCT_COMPLETION_REPORT.md))* |
| **M7** | Final public HTTPS rollout (sau `git push` của Owner), clean `git archive`, PDF 1-A4/Slide/Video | G1–G6 | **G7** | **`BLOCKED`** *(chờ Owner push & M7 media)* |

---

## 3. Bản đồ Tương thích API & Dự kiến Thay đổi theo Milestone

### 3.1. Cam kết tương thích ngược V4
- Giữ nguyên 100% endpoint `/api/v1/*`, cấu trúc `ProblemDetails`, mã lỗi hiện hữu, cookie `sg_session`/`sg_csrf`, `X-CSRF-Token`, `Idempotency-Key`, giới hạn `64 KB` mặc định, và 3 trang `/report`, `/investigation`, `/patterns`.
- Mọi trường DTO mới (ví dụ feature capabilities trong `/api/v1/session`) đều mang tính bổ sung (`additive/optional`).

### 3.2. Dự kiến thay đổi chính từng Milestone
- **M2 (Protect):**
  - Backend: thêm `FeatureFlagsOptions` (`Features__ProtectEnabled`, `DiscoveryEnabled`, `DashboardEnabled`, `ImageInputEnabled`) trong `ScamGraphOptions.cs`, ánh xạ qua `Program.cs` / `appsettings.json` / `.env.example` / `docker-compose.yml`.
  - Frontend: thêm `pages/ProtectPage.tsx`, `features/protect/{ScamInput,RiskResult,EvidenceHighlights,SafetyActionList,KnowledgeMatch}.tsx`; cập nhật `App.tsx`, `AppLayout.tsx`, `SessionContext.tsx` (abort stale requests, clear state khi đổi role/reset).
- **M3 (Discovery):**
  - Backend: thêm `Features/Discovery/{ReportClusteringService,EmergingPatternService,DiscoveryReviewService}.cs`, `Contracts/DiscoveryContracts.cs`, `DiscoveryOptions`; migration `AddDiscoveryCandidates` (`discovery_candidates`, `discovery_candidate_reports` với composite workspace FKs); tách nội bộ `PrepareDraftAsync`/`PersistPreparedDraftAsync` trong `PatternLifecycleService.cs` để tạo draft + cập nhật candidate trong cùng 1 transaction ngắn; cập nhật thứ tự xóa trong `WorkspaceDemoService.cs`.
  - Frontend: `pages/DiscoveryPage.tsx`, `features/discovery/*`.
- **M4 (Dashboard):**
  - Backend: `Features/Dashboard/DashboardQueryService.cs`, `Contracts/DashboardContracts.cs`, `GET /api/v1/dashboard/overview?days=7` (Analyst only, 100% SQL aggregates).
  - Frontend: `pages/DashboardPage.tsx`, `features/dashboard/*`.
- **M5 (Image — Tùy chọn):**
  - Backend: `Features/Inputs/{ImageInputService,InputValidationService}.cs`, `Contracts/InputContracts.cs`, `POST /api/v1/inputs/image/extract` (chỉ nới body cap `2 MiB + 64 KiB` cho riêng endpoint này, kiểm tra magic bytes + pixel cap + `syntheticConfirmed=true` + quota guard).
  - Frontend: sửa `api/client.ts` không đặt `Content-Type: application/json` khi body là `FormData`; thêm `ImageInput.tsx` + `ExtractedTextReview.tsx`.

---

## 4. Trạng thái Quyết định Chủ dự án (`2026-11-29`)
1. **Nhánh Git & Hạ tầng Public HTTPS (`M1.5`):** Nhánh `upgrade/scamgraph-v5` đã triển khai công khai `\$0` tại **`https://scamgraph-v5.onrender.com`** (**Render Free Docker Web + Neon Free PostgreSQL 17 `pgvector` + Gemini Free Tier `15 RPM / 250K TPM / 500 RPD`**) và được Chủ dự án **chấp thuận có điều kiện (`G1 = CONDITIONALLY_ACCEPTED`)**, phần kiểm chứng public bổ sung sẽ đóng trong M6 Chặng 4.
2. **Lộ trình M6 gồm 4 chặng đã được phê duyệt:**
   - **Chặng 1 (`PASS_LIVE` — đã hoàn tất):** Xác minh Hybrid Provider (`gemini-3.8-flash` `AnthropicMessages` + `gemini-embedding-001` với `1,000 ms` pacing trên quota `100 RPM / 30K TPM / 1,000 RPD`), tách pacing & ngân sách Chat/Embedding, cô lập khóa chéo miền, nâng cấp `EvalRunner` + đóng backlog M1.4, full Local Docker Live E2E (`m6-stage1-local-docker-e2e.sanitized.json`).
   - **Chặng 2 (`CLOSED_WITH_QUOTA_CHECKPOINT` — chờ Owner review):** Hoàn tất Stage 2A hardening, Discovery V5 **100%** (`36` val + `60` test, [`V5_DISCOVERY_EVALUATION_REPORT.md`](./V5_DISCOVERY_EVALUATION_REPORT.md)), Prevention Validation `ALL` **100%** (`20×5`) và Held-Out Test checkpoint (`A/B/C` 40/40, `D_NO_CARDS` 34/40; `D` & Stability dừng sạch tại `1gw.gwai.cloud` `HTTP 429` theo chỉ đạo không gọi thêm Chat API của Chủ dự án, [`V5_EVALUATION_REPORT.md`](./V5_EVALUATION_REPORT.md)).
   - **Chặng 3:** Guided Demo Onboarding cho Ban Giám Khảo (0 AI calls khi nạp kịch bản mẫu) + chuẩn hóa `<title>`/metadata UI.
   - **Chặng 4:** Final Security & A11y QA + đóng M6.0 trên `https://scamgraph-v5.onrender.com` để chốt `G1` & `G6`.
