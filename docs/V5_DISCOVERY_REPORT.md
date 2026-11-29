# ScamGraph V5 — Báo cáo Triển khai & Kiểm chứng M3 Emerging Scam Discovery (`docs/V5_DISCOVERY_REPORT.md`)

Ngày cập nhật: `2026-11-28`  
Nhánh: `upgrade/scamgraph-v5`  
Đặc tả tham chiếu: [`IMPLEMENT_V5.md §8`](../IMPLEMENT_V5.md)  
Trạng thái Gate **`G3`**: **`PASS` / `PASS_LIVE`**

---

## 1. Kiến trúc & Quy tắc An toàn M3

M3 bổ sung khả năng phát hiện các **cụm báo cáo có hành vi lừa đảo tương đồng nhưng chưa được bao phủ bởi kho Pattern Card đã duyệt**, giữ nguyên vòng kiểm soát Human-in-the-Loop trước khi bất kỳ tri thức mới nào đi vào hệ thống RAG của *ScamGraph Protect*:

1. **Thuật toán gom cụm tất định `complete-link-v1` (`ReportClusteringService.cs`):**
   - **0 lượt gọi LLM / Embedding bổ sung khi quét:** Tái sử dụng vector nhúng mới nhất (`report_vectors.IsLatestForReport = true`) của các báo cáo đã phân tích thành công trong cửa sổ `lookbackDays` (`1..30`, mặc định `7`).
   - **Tiền xử lý chặt chẽ:** Khử trùng lặp nội dung (`SourceTextRedacted` + `DescriptorText`), loại vector `null`, sai chiều (`!= EmbeddingDimension`), zero-norm, hoặc chứa `NaN`/`Infinity`, sắp xếp tất định trước khi cắt `MaxReports = 200`.
   - **Complete-link agglomeration:** Đòi hỏi **tất cả các cặp** trong cụm đạt `cosine >= IntraClusterThreshold (0.78)` để ngăn hiệu ứng chuỗi (*chaining*), giới hạn `MinClusterSize = 3`, `MaxClusterSize = 10`, chọn **medoid** (thành viên có tổng cosine nội cụm cao nhất) làm báo cáo đại diện.
   - **Cổng chất lượng & chống nhiễu:** Mỗi cụm phải có tối thiểu `MinSuspiciousMembers = 2` và `MinGroundedMembers = 2` (tránh cụm thuần tin hợp lệ tạo đề xuất giả), giới hạn tối đa `MaxCandidatesPerScan = 20`.
2. **Đối chiếu bao phủ kho tri thức (`CoverageStatus`):**
   - Tách biệt rõ `no_active_cards` (workspace chưa có Pattern Card đã duyệt nào) với `below_threshold` (`bestPatternSimilarity < PatternCoverageThreshold = 0.65`, kèm `noveltyScore = 1 - bestPatternSimilarity`).
   - Nếu Pattern Card đang hoạt động bị thiếu vector hoặc lệch cấu hình model/dimension/descriptor → fail-closed `409 DISCOVERY_COVERAGE_UNAVAILABLE`, **không** đánh nhãn nhầm là `no_active_cards`.
   - **0 tự động tạo `evidence_links`:** Quá trình quét chỉ ghi `discovery_candidates` và `discovery_candidate_reports`.
3. **Lược đồ & Migration PostgreSQL (`20261128130642_AddDiscoveryCandidates`):**
   - Bổ sung thuần túy (`additive-only`, không sửa bảng V4 hay cột `vector`):
     - `discovery_candidates` (ràng buộc `CK_discovery_candidates_best_pair`, `CK_discovery_candidates_draft_pair`, unique `(WorkspaceId, WorkspaceGeneration, Fingerprint)`, partial unique `(WorkspaceId, DraftVersionId)` khi khác `NULL`, FKs tổ hợp theo `WorkspaceId`).
     - `discovery_candidate_reports` (PK `(WorkspaceId, CandidateId, ReportId)`, FKs tổ hợp tới `reports` và `analyses` theo `WorkspaceId`).
   - Cập nhật `WorkspaceDemoService.ResetWorkspaceAsync` lấy khóa `FOR UPDATE` trên hàng `workspaces` và xóa `discovery_candidate_reports` / `discovery_candidates` trước khi xóa `pattern_cards`/`analyses`/`reports`.
4. **Tính nguyên tử & An toàn Đồng thời (`DiscoveryReviewService.cs` & `PatternLifecycleService.cs`):**
   - Tách `PrepareDraftInternalAsync` (tạo đề xuất AI + chuẩn bị dữ liệu bên ngoài DB transaction ngắn) và `PersistPreparedDraftInTransactionAsync` (ghi `pattern_cards`, `pattern_versions`, `pattern_sources`, audit event và cập nhật `discovery_candidates` sang `draft_created` **trong cùng một transaction**, giữ nguyên khóa `FOR UPDATE` theo thứ tự `workspaces -> discovery_candidates -> patterns`).
   - Bảo vệ concurrency tại `QuotaAndConcurrencyGuard`: `409 DISCOVERY_SCAN_IN_FLIGHT`, `429 DISCOVERY_SCAN_RATE_LIMIT`, `409 DISCOVERY_DRAFT_IN_FLIGHT`.
   - Kiểm tra dữ liệu cũ (`IsStale`): phát hiện trước & ngay trong transaction nếu `WorkspaceGeneration`, tập Pattern Card đang hiệu lực, hoặc `AnalysisId` của thành viên thay đổi.

---

## 2. Giao diện Analyst `/discovery`

- Route `/discovery` nằm trong shell vận hành `AppLayout` dành riêng cho vai trò **Analyst** khi `Features:DiscoveryEnabled = true` (ẩn khỏi Reporter và chặn tải API bằng `DiscoveryRouteGuard`).
- Hiển thị đồng bộ điểm nhấn tím `#6D28D9`, gồm:
  - `ScanControls`: chọn cửa sổ quét `7 / 14 / 30` ngày, nút `"Quét báo cáo"`, bộ lọc trạng thái (`Tất cả`, `Chờ rà soát`, `Đã tạo bản nháp`, `Đã bỏ qua`, `Dữ liệu cũ`), và dải thống kê quét.
  - `CandidateList` & `CandidateDetail`: hiển thị `cohesion`, `meanSimilarity`, `noveltyScore` dưới dạng **số thập phân `0.xx` (không dùng `%`)**, huy hiệu `"Báo cáo đại diện"`, trích dẫn nguồn có kiểm chứng, cảnh báo khi cụm có báo cáo đối chứng/điều kiện loại trừ khớp (`status === 'matched'` hoặc `riskLevel !== 'suspicious'`), cảnh báo stale + nút `"Quét lại báo cáo"`.
  - `ReviewActions`: bắt buộc nhập lý do + xác nhận rà soát để `"Rà soát và tạo bản nháp"` (chuyển thẳng sang `/patterns?selected=<patternId>`) hoặc `"Bỏ qua đề xuất"`.

---

## 3. Kết quả Kiểm chứng Tự động (Mock + Real PostgreSQL 17)

| Bộ kiểm thử | Phạm vi xác minh chính | Kết quả |
|---|---|---|
| `ScamGraph.UnitTests` (`DiscoveryClusteringTests.cs`) | Normalize/reject vector NaN/Inf/zero/wrong-dim, complete-link chống chaining, chọn medoid đối xứng, dedup & lọc cụm thuần benign, coverage gate & cap `MaxCandidatesPerScan` | **`25/25` PASS (`0` skipped)** |
| `ScamGraph.IntegrationTests` (`DiscoveryIntegrationTests.cs` + `T22`) | RBAC (`403` Reporter), CSRF (`403`), cross-workspace `404`, `FEATURE_DISABLED`, 0 auto `EvidenceLinks`, `DISCOVERY_COVERAGE_UNAVAILABLE`, dedup/dismiss idempotency, staleness, migration V4→V5 trên **PostgreSQL 17 + pgvector**, rollback nguyên tử (`InjectTransactionFailureForTesting`), race `create-draft` đồng thời (chỉ 1 card), race `dismiss` vs `create-draft`, race `scan` vs `reset`, closed-loop Discovery→Draft (`draft_only` vẫn bị loại khỏi RAG)→Approve→Protect RAG | **`16/16` PASS (`0` failed, `0` skipped — 4/4 suite PostgreSQL thật PASS)** |
| Frontend Vitest (`DiscoveryPage.test.tsx` + `Protect` + `StatusBadges`) | Empty state, scan flow & zero `%`, stale candidate khóa nút, tạo bản nháp chuyển `/patterns?selected=...`, `409` coverage error, route guards cho Reporter & feature flag off | **`14/14` PASS** (`tsc -b && vite build` `0` lỗi) |
| Playwright E2E (`scamgraph-v4.spec.ts` + `scamgraph-v5.spec.ts`) | Hồi quy V4, Consumer Protect M2.1, 6 viewports (`320px..1440px`), và luồng Analyst M3 (`/discovery` trống → 4 báo cáo → quét → tạo bản nháp → duyệt → `/protect` khớp biến thể mới) | **`4/4` PASS** |

---

## 4. Kết quả Chạy Thật trên Docker + Live Gemini Free Tier (`127.0.0.1:8088`)

Thực thi script tái lập qua trình duyệt Edge thật kết nối API Docker (`PostgreSQL 17.12` + `gemini-3.5-flash-lite` + `gemini-embedding-001`, `1536` dims, chi phí **`\$0.00`**):

1. **Thiết lập kịch bản (5 báo cáo giả lập qua UI `/report`):**
   - 3 báo cáo lừa đảo nhiệm vụ / tuyển cộng tác viên có diễn đạt đa dạng nhưng chung kịch bản nộp phí kích hoạt/xác minh/bảo đảm (`DEMO_TASK_LIVE_01`, `DEMO_TASK_LIVE_02`, `DEMO_TASK_LIVE_03`).
   - 1 báo cáo mạo danh công an (`DEMO_POLICE_LIVE_01`) + 1 thông báo biến động số dư ngân hàng hợp lệ (đối chứng).
2. **Kết quả `POST /api/v1/discovery/scan` đo được trực tiếp:**
   - `eligibleReportCount`: `5`, `scannedReportCount`: `5`, `duplicateReportCount`: `0`, `skippedInvalidVectorCount`: `0`
   - `cohesiveClusterCount`: `1`, `newCandidateCount`: `1` (2 báo cáo ngoài nhóm — mạo danh công an & thông báo ngân hàng — được tách khỏi cụm).
   - `coverageStatus`: `no_active_cards` (workspace mới chưa có Pattern Card đã duyệt).
   - Chỉ số thật từ `gemini-embedding-001`: **`cohesion = 0.8033`**, **`meanSimilarity = 0.8102`** (`similarityToMedoid`: `1.00`, `0.8150`, `0.8121`).
3. **Vòng khép kín Human-in-the-Loop → Consumer Protect:**
   - Chuyên viên xác nhận & bấm `"Rà soát và tạo bản nháp"` → Live Gemini `gemini-3.5-flash-lite` tạo **`PAT-001 · Version 1`** (*"Lừa đảo tuyển cộng tác viên làm nhiệm vụ nhận hoa hồng"*), `status = draft_only`.
   - Sau khi chuyên viên phê duyệt `v1`, kiểm tra tin nhắn biến thể mới (`DEMO_TASK_VARIANT_99`, *"hoàn hoa hồng 18%"*, *"phí giải ngân"*) tại Consumer `/protect`: hệ thống cảnh báo **`"Khoan chuyển tiền!"`**, trích nguyên văn `“hoàn hoa hồng 18%”`, và hiển thị mục **`"Thủ đoạn tương tự"`** dẫn chiếu đúng kịch bản mới duyệt.
4. **Bộ ảnh chụp đối chứng thị giác đã kiểm tra:**
   - [`01-discovery-empty.png`](./screenshots/v5-discovery/01-discovery-empty.png)
   - [`02-discovery-scan-results.png`](./screenshots/v5-discovery/02-discovery-scan-results.png)
   - [`03-discovery-candidate-detail.png`](./screenshots/v5-discovery/03-discovery-candidate-detail.png)
   - [`04-discovery-created-draft-pattern.png`](./screenshots/v5-discovery/04-discovery-created-draft-pattern.png)
   - [`05-protect-matched-discovered-pattern.png`](./screenshots/v5-discovery/05-protect-matched-discovered-pattern.png)

---

## 5. Giới hạn & Ràng buộc Vận hành được Ghi nhận Trung thực

- **Phạm vi đơn bản sao (Single-replica concurrency guard):** Khóa `AcquireDiscoveryScanSlotAndCheckRateLimit` và `AcquireDiscoveryDraftSingleFlight` dùng trạng thái bộ nhớ trong process (`QuotaAndConcurrencyGuard`), giả định API staging chạy **1 replica** kết hợp với unique index & `FOR UPDATE` ở tầng PostgreSQL.
- **Nhạy cảm với kích thước mẫu và diễn đạt trên tập nhỏ:** Ngưỡng `IntraClusterThreshold = 0.78` yêu cầu các báo cáo chia sẻ cấu trúc hành vi đủ gần trong không gian `gemini-embedding-001`; các biến thể quá rời rạc hoặc ít hơn 3 báo cáo độc lập sẽ không tạo candidate.
- **Không tự động kích hoạt RAG:** Mọi bản nháp tạo từ Discovery đều ở trạng thái `draft_only` cho đến khi chuyên viên đối chiếu trích dẫn và bấm phê duyệt thủ công tại `/patterns`.

---

## 6. Đóng gói Tăng cường Đồng thời M3.1 (`6830ad9`)

Theo yêu cầu hoàn thiện trước khi bước vào M4, nhánh `upgrade/scamgraph-v5` đã hoàn tất commit riêng **`6830ad9`** (`fix(discovery): harden workspace locking, replay status, and snapshot revalidation`):

- **Giao thức khóa thống nhất (`WorkspaceLockHelper`):** Khóa hàng PostgreSQL theo thứ tự cố định **`workspaces -> discovery_candidates -> pattern_cards -> reports`** xuyên suốt `PatternLifecycleService`, `DiscoveryReviewService`, `ReportAnalysisWorkflowService` và `EmergingPatternService` nhằm loại trừ nguy cơ deadlock/race giữa phân tích, reset workspace, duyệt/từ chối thẻ và tạo draft từ Discovery.
- **Bảo vệ Reset giữa lúc gọi AI tạo draft & tái kiểm chứng vector thành viên:** Sau bước `PrepareDraftInternalAsync` ngoài DB lock, service khóa workspace và kiểm tra `CurrentGeneration`; hàm `ScanAsync` tải lại `IsLatestForReport` (kèm `AnalysisId`, `Model`, `Dimension`, `DescriptorVersion`) trước khi insert candidate để tránh ghi snapshot cũ khi thành viên vừa được tái phân tích.
- **Trạng thái replay chính xác trên `create-draft`:** Khi gọi lặp lại `POST /api/v1/discovery/candidates/{id}/create-draft`, trường `PatternStatus` truy vấn trạng thái thực tế hiện tại của `PatternCard` (`draft_only`, `active`, `revoked`) thay vì ghi cứng `draft_only`.
- **Kiểm chứng trên PostgreSQL 17 thật + Script tái lập:** Test `M3_1_Postgres_SharedLocks_ResetDuringDraft_MemberReanalysis_ReplayStatus_And_ActiveKbCoverage` (`17/17` integration pass, `0` skipped tại thời điểm commit M3.1) và script [`scripts/reproduce-m3-discovery-demo.mjs`](../scripts/reproduce-m3-discovery-demo.mjs).
