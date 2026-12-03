# ScamGraph V5 — Báo cáo Hoàn thiện Sản phẩm (`V5_PRODUCT_COMPLETION_REPORT.md`)

Ngày hoàn thiện: `2026-12-03`  
Nhánh Git: `upgrade/scamgraph-v5`  
Mục tiêu: Hoàn thiện **ScamGraph V5** theo chỉ đạo **Product Completion Mode** phục vụ **MoMo Techday** (**Protect · Discovery · Intelligence Workspace**).

---

## 1. Các Hạng mục Đã Hoàn thiện

### 1.1. Sửa Lỗi Lõi Sản phẩm (`Phase A` — Commit `424f9bb`)
- **Discovery Option A+ (`PatternCoverageThreshold = 0.75`, `AlgorithmVersion = "complete-link-v2"`):** Chuẩn hóa đánh giá bao phủ cụm yêu cầu **một Pattern Card đơn lẻ** đạt đồng thời `meanSim >= 0.75` và ít nhất `ceil(2/3 * n)` thành viên `>= 0.75` (`ReportClusteringService.EvaluateClusterCoverage`), đánh dấu cụm cũ là `stale` khi đổi `AlgorithmVersion` (`EmergingPatternService`, `DiscoveryReviewService`). Mở khóa phát hiện cụm hành vi mới (`Novel Recall`) ngay cả khi kho đã có thẻ tri thức active.
- **Khử trùng lặp báo cáo chính xác bằng HMAC (`ContentFingerprint`):** Thêm cột `reports.ContentFingerprint` (`nvarchar(64)`, migration additive `20261203111500_AddReportContentFingerprint`), tính `HMAC-SHA256` theo workspace trước khi redaction che chuỗi giống nhau (tránh biến các bản sao y nguyên thành một cụm Discovery ảo).
- **An toàn JSON Parser & Retry `408` (`OpenAiProviderClient.cs`):** Thay `.GetString()` trần bằng kiểm tra `ValueKind` (chấp nhận cả `schemaVersion` số `1` và chuỗi `"1"`), bắt `InvalidOperationException` thành `503 AI_INVALID_SCHEMA` sạch, thêm retry cho HTTP `408`.

### 1.2. Hành trình Vụ việc Mẫu Có Hướng dẫn (`Phase B` — Commit `9eec589`)
- **Backend (`POST /api/v1/demo/workspaces/current/load-sample-case`):** Nạp nguyên tử `15` báo cáo tổng hợp thực từ tập Validation V5 (cụm mới `eSIM 5G`, cụm đã biết `CV/CTV`, cặp trùng định danh `DEMO_DEC_VAL_01` tạo `3` `EvidenceLink`, `3` đối chứng lành tính, `2` thiếu thông tin) + `1` thẻ `PAT-001` active với **`0` lượt gọi AI**, bất biến khi bấm lặp lại (idempotent), khóa nguyên tử theo `WorkspaceLockHelper` và không reset hạn mức ngân sách toàn cục.
- **Frontend (`GuidedJourneyContext`, `GuidedJourneyBar`, `/protect` Banner):** Giao diện chọn 2 hướng ngay trên `/protect` (*"Tự kiểm tra tin nhắn"* / *"Khám phá vụ việc mẫu"*), thanh hướng dẫn 8 bước bám sát thực trạng người dùng, Bước 7 tự điền sẵn biến thể `eSIM` mới để kiểm chứng RAG (không tự động bấm gửi).

### 1.3. Native Multimodal Protect & Bảo mật Đầu ra (`Phase C` + Commit `c6846c9` + Release Closure)
- **Unified Native Multimodal (`POST /api/v1/protect/submit`, `Features:ImageInputEnabled=true`):** Tiếp nhận đồng thời **chỉ văn bản**, **chỉ ảnh**, hoặc **văn bản + ảnh** trong **1 multipart request duy nhất** (`2 MiB + 64 KiB` cho riêng endpoint này, giữ nguyên trần `64 KB` toàn cục); giải mã kiểm tra `SKCodec` (từ chối ảnh động và ảnh `IncompleteInput`, giới hạn đồng thời `2` decode, `≤ 4096×4096 px`, `≤ 12 MP`, xóa EXIF/XMP/ICC trong RAM) trước khi gọi AI và xóa sạch buffer ảnh khỏi RAM ngay sau bước extraction.
- **Native Multimodal Chat Adapter:** Gửi ảnh đã làm sạch và văn bản người dùng nhập cùng một lúc tới Chat API (hỗ trợ `AnthropicMessages` `base64` tool-use và `OpenAiChatCompletions` `image_url`), giảm luồng chính từ `4` xuống `3` calls (`0` gọi Vision OCR riêng), hiển thị riêng `visualObservations` và nguồn bằng chứng `user_text` vs `image_text`.
- **Khóa chặt điểm cuối Vision cũ & Bảo vệ mọi trường AI sinh:** Điểm cuối dự phòng `/api/v1/inputs/image/extract` mặc định tắt (`Features:LegacyImageOcrEndpointEnabled=false` → `404 FEATURE_DISABLED`) và không bao giờ tự kế thừa khóa/endpoint từ Chat/Gateway (`503 AI_CREDENTIAL_MISSING` nếu thiếu thông số Vision tường minh). Toàn bộ trường AI sinh (`ClaimedRole`, `RequestedAction`, `BehaviorSteps`, `Exclusions`, `Unknowns`, `VisualObservations`, `Summary`, `Advice`, `ExclusionChecks`, `MatchReason`) đều qua `RedactionAndEntityService` chặn bí mật `422` (không echo chuỗi nhạy cảm) và che PII trước `DescriptorBuilder`/DB.
- **Frontend (`UnifiedProtectComposer.tsx`):** Khung nhập thống nhất hỗ trợ đính kèm, kéo-thả, dán `Ctrl+V` và gửi một chạm không qua bước OCR trung gian.

### 1.4. Guided Demo Hardening & Branding V5
- Bổ sung kiểm chứng fail-closed (`ValidateFixtureTextOrThrow` HTTP `500`, không echo bí mật), gỡ bỏ trích dẫn `Similarity = 0.85` biên soạn sẵn trên `guided_demo_fixture_v5.json` (`0` bản ghi `AnalysisPatternRefs` giả tạo khi nạp), và tách rõ provenance giữa trích xuất/vector cache từ phiên live với phần tóm tắt/khuyến nghị biên soạn cho demo.
- Bổ sung [favicon.svg](file:///d:/ScamGraph/src/scamgraph-web/public/favicon.svg), `<title>`/OG metadata và `RouteTitleUpdater`.

---

## 2. Kết quả Kiểm thử & Kiểm chứng Hiện trạng (`2026-12-03`)

| Hạng mục | Phạm vi / Điều kiện | Kết quả | Bằng chứng |
|---|---|---|---|
| **Build & Package Audit** | `dotnet build ScamGraph.sln -m:1` + `dotnet list ScamGraph.sln package --vulnerable` | **`PASS` (`0` warnings, `0` errors, `0` CVEs)** | Tất cả 4 project `.NET 10` sạch lỗ hổng |
| **Backend Unit Tests** | `ScamGraph.UnitTests` (`mock` / offline) | **`38/38 PASSED`** (`0` failed, `0` skipped) | Gồm `ProductCompletionUnitTests` & `AiAdapterContractTests` (`Option A+`, multimodal privacy redaction, fail-closed fixture check, legacy Vision isolation) |
| **Backend Integration Tests (Real PostgreSQL 17 + `pgvector`)** | `REQUIRE_POSTGRES_TESTS=true dotnet test ScamGraph.sln` | **`27/27 PASSED`** (`0` failed, `0` skipped) | Xác minh toàn bộ `27` integration test (gồm `8` PG suites: migration `AddReportContentFingerprint`, `pgvector`, Guided Demo `0` fabricated `AnalysisPatternRefs`, Native Multimodal `text_and_image` persistence) |
| **Linux Docker Release Image (`Dockerfile`)** | `scamgraph-api:v5-release` (`Mock` / `Testing`) | **`PASS`** | `/health/live=200`, `/health/ready=200`, Linux `SkiaSharp` `POST /api/v1/protect/submit` (`text_and_image`) `= 200`, `/api/v1/inputs/image/extract = 404` |
| **Frontend Vitest + Build** | `src/scamgraph-web` (`test` & `tsc -b && vite build`) | **`26/26 PASSED` + Build OK (`2.63s`)** | Protect Multimodal (`16` tests), Discovery (`4`), Dashboard (`3`), StatusBadges (`3`) |
| **Playwright E2E (`V4 + V5`)** | `tests/e2e/scamgraph-v4.spec.ts` (frozen) + `scamgraph-v5.spec.ts` (`AI__Mode=mock`) | **`PASSED` tại `c6846c9`** | V4 E2E + V5 Protect Multimodal + Guided Demo + Workspace + Discovery |
| **Gateway Native Multimodal Smoke (`1gw.gwai.cloud`)** | `scripts/multimodal-gateway-smoke.mjs` (`gemini-4-hydrogen`, `AnthropicMessages`, ảnh + text + tool schema) | **`PASS` (`HTTP 200`, `10,342 ms`)** | [`docs/evidence/m6-gateway-multimodal-smoke.sanitized.json`](./evidence/m6-gateway-multimodal-smoke.sanitized.json): **`5/5`** dấu hiệu chỉ xuất hiện trong ảnh (`DEMO_ACCOUNT_IMG_CHECK01`, `esim-khancap-new99.invalid`, `200.000`, `phí kích hoạt`, `hoàn tiền`), `stopReason=tool_use`, `requiredFieldsPresent=true` *(alias do gateway cung cấp, chưa xác minh model vật lý phía sau gateway; lượt gọi trước cho `gemini-3.8-flash` cũ từng bị `403 model_not_allowed`)* |
| **Public Acceptance trên bản Render mới** | `CONFIRM_LIVE_ACCEPTANCE=true node scripts/v5-final-public-acceptance.mjs` | **`PENDING_OWNER_DEPLOY`** | Đã sửa chặt script (`CONFIRM_LIVE_ACCEPTANCE=true`, strict status, cite + revoke + post-revoke + combined `text_and_image` + unconditional isolation); chờ push/sync ENV trên Render Dashboard |

---

## 3. Hạng mục Nghiên cứu Học thuật Dừng theo Chỉ đạo Chủ Dự án (`DEFERRED_BY_OWNER`)

Theo **Owner Directive — Product Completion Mode**, toàn bộ benchmark học thuật mở rộng đã dừng sạch, bảo toàn nguyên vẹn toàn bộ artifact lịch sử `evaluation/results/*` và `evaluation/results_v5/*`:

| Hạng mục | Trạng thái | Ghi chú |
|---|---|---|
| Discovery V5 mở rộng / quét nhiều ngưỡng `similarity` | `DEFERRED_BY_OWNER` | Kết quả Discovery V5 (`36` val + `60` test) đã chốt và giữ nguyên tại [`docs/V5_DISCOVERY_EVALUATION_REPORT.md`](./V5_DISCOVERY_EVALUATION_REPORT.md) |
| Prevention V5 `ALL` Held-Out Test (`40/40` `D` còn lại) | `DEFERRED_BY_OWNER` | Đã chốt checkpoint ~`85%` (`A/B/C` `40/40`, `D_NO_CARDS` `34/40`) tại [`docs/V5_EVALUATION_REPORT.md`](./V5_EVALUATION_REPORT.md) |
| Stability Repetitions (`12×3` lần), so sánh thêm model AI, nghiên cứu năng suất chuyên viên | `DEFERRED_BY_OWNER` | Không chi thêm quota/token cho thực nghiệm học thuật |

---

## 4. Việc Chủ Dự án Cần Làm Để Mở Khóa Render Deploy & Nộp Bài MoMo Techday (`M7`)

1. **Đẩy nhánh lên GitHub & cập nhật Render Environment (`Hybrid gemini-4-hydrogen + gemini-embedding-001`):**
   ```powershell
   git push origin upgrade/scamgraph-v5
   ```
   *(Cập nhật trên Render Dashboard khớp [`render.yaml`](../render.yaml): `AI__ChatProtocol=AnthropicMessages`, `AI__BaseUrl=https://1gw.gwai.cloud/v1`, `AI__ChatModel=gemini-4-hydrogen`, `AI__ApiKey=<GWAI_KEY>`, `AI__EmbeddingBaseUrl=https://generativelanguage.googleapis.com/v1beta/openai/`, `AI__EmbeddingApiKey=<GOOGLE_API_KEY>`, `AI__EmbeddingModel=gemini-embedding-001`, `AI__EmbeddingDimension=1536`, `AI__DescriptorVersion=desc-v1`, `Features__ImageInputEnabled=true`, `Features__LegacyImageOcrEndpointEnabled=false`, `Discovery__PatternCoverageThreshold=0.75`, `Discovery__AlgorithmVersion=complete-link-v2`).*
2. **Chạy 1 lượt kiểm chứng live trên URL công khai sau khi Render deploy:**
   ```powershell
   $env:CONFIRM_LIVE_ACCEPTANCE = "true"
   $env:STAGING_URL = "https://scamgraph-v5.onrender.com"
   node scripts/v5-final-public-acceptance.mjs
   ```
3. **Đóng gói hồ sơ nộp bài M7:**
   - Xuất [`docs/V5_PUBLIC_DEMO_GUIDE.md`](./V5_PUBLIC_DEMO_GUIDE.md) ra **PDF tối đa 1 trang A4** có chứa URL công khai `https://scamgraph-v5.onrender.com`.
   - Tạo **Slide PDF (`≤ 10` trang)** và **Video demo sản phẩm thật (`≤ 3` phút)**.
   - Tạo gói mã nguồn sạch đã loại bỏ `.env`, `bin`/`obj`/`node_modules`, benchmark log dư thừa:
     ```powershell
     node scripts/prepare-clean-submission.mjs
     Compress-Archive -Path "artifacts\submission-staging\ScamGraph-V5-Source\*" -DestinationPath "ScamGraph-V5-MoMoTechday.zip" -Force
     ```
