# ScamGraph V5 — Báo cáo Triển khai M3.1 & M4 (*Fraud Intelligence Workspace*)

Ngày lập: `2026-11-28`  
Nhánh Git: `upgrade/scamgraph-v5`  
Commit 1 (M3.1 Concurrency Hardening): `6830ad9` (`fix(discovery): harden workspace locking, replay status, and snapshot revalidation`)  
Commit 2 (M4 Workspace & Analyst Layout): *Tệp & bằng chứng trong lần hoàn tất này trên `upgrade/scamgraph-v5`*  
Trạng thái: **`PASS` / `PASS_LIVE`** (`G4 = PASS`; `G1` tiếp tục giữ **`BLOCKED`** cho đến khi Owner chọn phương án hosting trong [`docs/V5_STAGING_HOSTING_PLAN.md`](./V5_STAGING_HOSTING_PLAN.md) và hoàn tất External E2E).

---

## 1. Tóm tắt Hai Commit Bàn giao Đúng Lộ trình

1. **Commit 1 — M3.1 Targeted Concurrency & Edge-Case Hardening (`6830ad9`):**
   - Chuẩn hóa thứ tự khóa hàng PostgreSQL **`workspaces -> discovery_candidates -> pattern_cards -> reports`** qua [`WorkspaceLockHelper.cs`](../src/ScamGraph.Api/Infrastructure/Persistence/WorkspaceLockHelper.cs), áp dụng đồng bộ trên [`PatternLifecycleService.cs`](../src/ScamGraph.Api/Features/Patterns/PatternLifecycleService.cs), [`DiscoveryReviewService.cs`](../src/ScamGraph.Api/Features/Discovery/DiscoveryReviewService.cs), [`ReportAnalysisWorkflowService.cs`](../src/ScamGraph.Api/Features/Analysis/ReportAnalysisWorkflowService.cs) và [`EmergingPatternService.cs`](../src/ScamGraph.Api/Features/Discovery/EmergingPatternService.cs).
   - Bảo vệ race `Reset` xảy ra trong lúc chuẩn bị draft AI (`PrepareDraftInternalAsync` ngoài DB lock → lấy lock theo thứ tự chuẩn và kiểm tra `workspace.CurrentGeneration`), tái xác thực `AnalysisId` / model / dimension / descriptor mới nhất của từng báo cáo thành viên trước khi ghi `discovery_candidates`, và trả về `PatternStatus` thực tế (`draft_only` / `active` / `revoked`) khi replay `create-draft`.
   - Bổ sung integration test thật trên PostgreSQL 17 (`M3_1_Postgres_SharedLocks_ResetDuringDraft_MemberReanalysis_ReplayStatus_And_ActiveKbCoverage`) và script tái lập [`scripts/reproduce-m3-discovery-demo.mjs`](../scripts/reproduce-m3-discovery-demo.mjs).

2. **Commit 2 — M4 *Fraud Intelligence Workspace* & Tái thiết kế Analyst Layout:**
   - **Backend `100%` SQL tổng hợp (`0` lượt gọi AI):** [`DashboardQueryService.cs`](../src/ScamGraph.Api/Features/Dashboard/DashboardQueryService.cs) phục vụ `GET /api/v1/dashboard/overview?days=7` (`Analyst` only, feature-flagged bởi `Features__DashboardEnabled=true`).
   - **Frontend Analyst Layout (`#6D28D9` đồng bộ Consumer Protect):** Thay thế header nặng nề bằng **Sidebar cố định `248px` trên desktop** và **Drawer trượt trên mobile (`390×844`)** trong [`AppLayout.tsx`](../src/scamgraph-web/src/components/AppLayout.tsx), giữ nguyên [`ProtectLayout.tsx`](../src/scamgraph-web/src/features/protect/ProtectLayout.tsx) của người dùng cuối hoàn toàn tách biệt.
   - **Dashboard `/workspace` & Polish điều hướng:** Trang tổng quan [`DashboardPage.tsx`](../src/scamgraph-web/src/pages/DashboardPage.tsx) với KPI theo kỳ, chỉ báo lọc đề xuất Discovery lỗi thời, bản tin hành động có deep-link (`/investigation?tab=evidence`, `/patterns?status=draft`, `/investigation?status=pending`), biểu đồ SVG 2 chuỗi ngày UTC có bảng số liệu thay thế hỗ trợ accessibility, và hàng đợi công việc toàn workspace.

---

## 2. Đặc tả Kỹ thuật & Ngữ nghĩa Dữ liệu M4 (`DashboardQueryService`)

| Thành phần | Quy tắc Tính toán & Cô lập Dữ liệu | File Liên quan |
|---|---|---|
| **Cấp báo cáo trong kỳ (`Period`)** | Đếm theo `Report` tạo trong `windowDays` (`1–30`, mặc định `7`), chỉ dựa trên bản `Analysis` mới nhất của mỗi báo cáo để tái phân tích nhiều lần **không làm phồng KPI**. Nếu bản mới nhất có `status = failed`, các kết luận `suspicious` cũ hơn bị ẩn khỏi `Period` và báo cáo được đếm vào `failedReports`. Các nhãn ngoài 3 nhóm chuẩn (nếu có) tách riêng vào `unknownAssessmentReports`. | [`DashboardContracts.cs`](../src/ScamGraph.Api/Contracts/DashboardContracts.cs)<br>[`DashboardQueryService.cs`](../src/ScamGraph.Api/Features/Dashboard/DashboardQueryService.cs) |
| **Toàn workspace (`Knowledge` & `Queues`)** | Đếm toàn bộ `activeCards`, `draftVersions`, `pendingReports`, `failedReports`, `evidenceCandidates` trong `CurrentGeneration` kể cả hồ sơ cũ hơn cửa sổ biểu đồ, giúp chuyên viên không bỏ sót việc tồn đọng. | [`DashboardQueryService.cs`](../src/ScamGraph.Api/Features/Dashboard/DashboardQueryService.cs) |
| **Loại trừ Discovery lỗi thời (`discoveryStaleExcluded`)** | Kiểm tra hàng loạt (batched `AsNoTracking`) trên các `PendingReview` Discovery candidate: nếu tập `ActiveVersionsSnapshotJson` khác tập thẻ `active` hiện tại, hoặc vector `IsLatestForReport` của thành viên đã thay đổi / model-dimension-descriptor đổi, đề xuất được cộng vào `discoveryStaleExcluded` thay vì `discoveryPending`. | [`DashboardQueryService.cs`](../src/ScamGraph.Api/Features/Dashboard/DashboardQueryService.cs) |
| **Tính nhất quán Snapshot & Bảo mật** | PostgreSQL thực thi trong transaction `IsolationLevel.RepeatableRead` (`READ ONLY`) để toàn bộ KPI/Trend/Queues đọc cùng một snapshot; SQL **không `SELECT` `RedactedText` / `OriginalText`**; mọi request chỉ đọc nên **`0` lượt gọi AI** và **`0` thay đổi quota**. Reporter gọi nhận `403`, feature flag tắt trả `404 FEATURE_DISABLED`. | [`Program.cs`](../src/ScamGraph.Api/Program.cs)<br>[`DashboardIntegrationTests.cs`](../tests/ScamGraph.IntegrationTests/DashboardIntegrationTests.cs) |
| **Biểu đồ UTC (`Trend`) & `Briefing`** | Điền đủ `N` ngày UTC (`0` cho ngày trống), gắn `isPartialDay: true` cho ngày UTC hiện tại; sinh gợi ý xác định (*deterministic*, không dùng LLM) dẫn thẳng tới đúng tab/filter công việc. | [`ReportTrendChart.tsx`](../src/scamgraph-web/src/features/dashboard/ReportTrendChart.tsx)<br>[`IntelligenceBriefing.tsx`](../src/scamgraph-web/src/features/dashboard/IntelligenceBriefing.tsx) |

---

## 3. Kiểm thử Tự động (Sau Chỉnh sửa Cuối cùng — Tách biệt Mock & Real PostgreSQL)

| Hạng mục | Lệnh chạy | Kết quả Thực tế | Chế độ AI / DB |
|---|---|---|---|
| **Backend Build + Unit + Integration (PostgreSQL thật)** | `REQUIRE_POSTGRES_TESTS=true` `dotnet test ScamGraph.sln -m:1 --no-restore` | **Exit `0`**: **`25/25` Unit + `19/19` Integration (`0` failed, `0` skipped — 6/6 suite trên PostgreSQL `17.12` + `pgvector`)** | `mock` + **Real PostgreSQL `17.12`** |
| **Kiểm thử M4 chuyên sâu (`DashboardIntegrationTests.cs`)** | Bao gồm trong lệnh `dotnet test` trên | Xác minh đủ: đếm đúng cấp báo cáo, tái phân tích không phồng số liệu, `failed` mới nhất che `suspicious` cũ, `unknownAssessmentReports`, hồ sơ 10 ngày trước ngoài kỳ nhưng vẫn nằm trong `Queues`, loại Discovery lỗi thời sau approve, `DashboardEnabled=false`, Reporter `403`, cô lập workspace/generation, không rò rỉ văn bản thô, và `0` quota | SQLite + **Real PostgreSQL `17.12`** (`RepeatableRead` snapshot) |
| **Frontend Vitest + TypeScript Build** | `npm --prefix src/scamgraph-web run test && npm --prefix src/scamgraph-web run build` | **Exit `0`**: **`17/17` passed** (`StatusBadges` 3 + `ProtectPage` 7 + `DiscoveryPage` 4 + `DashboardPage` 3); `tsc -b && vite build` `0` lỗi | Mock Unit (Vitest) |
| **Playwright E2E (`V4` + `V5` Đầy đủ)** | `npm --prefix src/scamgraph-web run test:e2e` (`127.0.0.1:5095`, `ASPNETCORE_ENVIRONMENT=Testing`) | **Exit `0`**: **`5/5` passed (`12.4s`)** (`scamgraph-v4.spec.ts` + Protect desktop + 6 viewport responsive + M3 Discovery + M4 Workspace empty→populated→filter→mobile drawer) | `AI__Mode=mock` (Edge headless) |

---

## 4. Kết quả Chạy Thật trên Docker + Live Gemini Free Tier (`127.0.0.1:8088`)

Chạy script tái lập [`scripts/reproduce-m4-workspace-demo.mjs`](../scripts/reproduce-m4-workspace-demo.mjs) nối trực tiếp stack Docker (`PostgreSQL 17.12 + pgvector 0.8.7` + `gemini-3.5-flash-lite` + `gemini-embedding-001`, chi phí **`\$0.00`**):

1. **Trạng thái trống ban đầu (`WS-759BCB · Gen 1`):**
   - `emptyOverview`: `totalReports = 0`, `analyzedReports = 0`, `activeCards = 0`, `discoveryPending = 0`, `briefing[0].kind = "onboarding"`.
2. **Sinh dữ liệu tổng hợp & Quét M3 Discovery Live:**
   - Gửi 6 báo cáo qua UI `/report` + Live Gemini (`3` nhiệm vụ cộng tác viên dùng chung `DEMO_ACCOUNT_M4_01`, `1` giả danh cán bộ điều tra `DEMO_POLICE_M4_01`, `1` hoàn tiền vận chuyển `DEMO_REFUND_M4_01`, `1` biên lai bảo trì hợp lệ) + `1` báo cáo chưa phân tích (`m4-invest.invalid`).
   - `POST /api/v1/discovery/scan`: quét **`6/6`** báo cáo, gom **`1` cụm gắn kết (`cohesion = 0.79`, `meanSimilarity = 0.80`)**, tạo **`1` đề xuất mới (`Đề xuất mới: 1`)** hiển thị đầy đủ trên `/discovery`.
3. **Tạo & Duyệt Pattern Card → Kiểm chứng Dashboard Tổng hợp:**
   - Phê duyệt **`PAT-001`** (*"Mẫu Lừa Đảo Giả Danh Cán Bộ Điều Tra"*, `active`) và tạo bản nháp **`PAT-002`** (*"Mẫu lừa đảo giả mạo đơn vị vận chuyển hoàn tiền đơn hàng"*, `draft_only`).
   - Quay lại `/workspace`, hệ thống trả về `populatedOverview` chính xác tới từng con số:
     - `period`: `totalReports = 7`, `analyzedReports = 6`, `suspiciousReports = 5`, `noClearIndicatorsReports = 1`, `pendingReports = 1`, `analyzingReports = 0`, `failedReports = 0`.
     - `knowledge`: `activeCards = 1`, `draftVersions = 1`.
     - `queues`: `evidenceCandidates = 1`, `draftVersions = 1`, `pendingReports = 1`, `discoveryPending = 0`, **`discoveryStaleExcluded = 1`** *(do `PAT-001` được phê duyệt sau thời điểm scan làm thay đổi snapshot `ActivePatternVersions` — chứng minh trực tiếp cơ chế lọc đề xuất Discovery lỗi thời hoạt động trên dữ liệu live)*.
     - `briefing`: 3 đầu việc hành động trực tiếp (`/investigation?tab=evidence`, `/patterns?status=draft`, `/investigation?status=pending`).
4. **Bộ 7 Ảnh chụp Thị giác Đã Kiểm tra (`docs/screenshots/v5-workspace/`):**
   - [`01-workspace-empty-desktop.png`](./screenshots/v5-workspace/01-workspace-empty-desktop.png)
   - [`02-workspace-populated-desktop.png`](./screenshots/v5-workspace/02-workspace-populated-desktop.png)
   - [`03-discovery-analyst-layout.png`](./screenshots/v5-workspace/03-discovery-analyst-layout.png)
   - [`04-investigation-analyst-layout.png`](./screenshots/v5-workspace/04-investigation-analyst-layout.png)
   - [`05-patterns-analyst-layout.png`](./screenshots/v5-workspace/05-patterns-analyst-layout.png)
   - [`06-mobile-analyst-drawer.png`](./screenshots/v5-workspace/06-mobile-analyst-drawer.png)
   - [`07-protect-consumer-regression.png`](./screenshots/v5-workspace/07-protect-consumer-regression.png)

---

## 5. Giới hạn & Ranh giới Trung thực được Ghi nhận

- **Múi giờ biểu đồ UTC:** Các cột ngày trong `Trend` nhóm theo ngày UTC (có nhãn chú thích rõ ràng và cờ `isPartialDay` cho ngày hiện tại) để đảm bảo kết quả nhất quán giữa PostgreSQL và client ở mọi múi giờ.
- **Không suy đoán số liệu ngoài dữ liệu thật:** Workspace chỉ hiển thị số liệu đếm trên dữ liệu tổng hợp của workspace hiện tại — không hiển thị "số tiền tiết kiệm được", SLA hay tỷ lệ giảm giả mạo mang tính quảng cáo.
- **Staging công khai & `G1`:** Hệ thống mới kiểm chứng ở mức Docker/local + Live Gemini; Gate **`G1`** vẫn giữ **`BLOCKED`** cho đến khi triển khai HTTPS công khai (`M1.5`) và chạy External E2E bằng [`scripts/staging-live-smoke.mjs`](../scripts/staging-live-smoke.mjs).
