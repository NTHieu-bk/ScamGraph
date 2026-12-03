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

### 1.3. M5 Image Intelligence MVP (`Phase C` — Commit `c627d28`)
- **Backend (`POST /api/v1/inputs/image/extract`, `Features:ImageInputEnabled=true`):** Giới hạn kích thước riêng `2 MiB + 64 KiB` cho riêng endpoint này (giữ nguyên trần `64 KB` Kestrel toàn cục cho mọi API khác); kiểm tra magic bytes PNG/JPEG, header `SKCodec` `≤ 4096×4096 px` / `≤ 12 MP` / `1` khung hình **trước** khi giải mã pixel; re-encode trong RAM bằng `SkiaSharp` `3.116.1` để xóa toàn bộ EXIF/XMP/ICC; bắt buộc `syntheticConfirmed=true`, chặn URL ngoài (`422`), chặn OTP/mật khẩu/thẻ ngay trên text trích xuất không lộ chuỗi nhạy cảm (`422`), **0** tạo báo cáo hay lưu tệp xuống đĩa trước bước người dùng xác nhận.
- **Frontend (`ImageInput.tsx`, `ExtractedTextReview.tsx`):** Tab **Văn bản / Hình ảnh** trên `/protect`, hỗ trợ kéo-thả / dán ảnh (`Ctrl+V`), dọn `URL.revokeObjectURL`, màn hình kiểm tra & chỉnh sửa chữ trích xuất bắt buộc trước khi gửi `Kiểm tra nội dung đã rà soát với AI`.

### 1.4. Branding & Chuẩn hóa Sản phẩm (`Phase D` — Commits `c627d28`)
- Thêm `public/favicon.svg`, chuẩn hóa `<title>ScamGraph — AI Fraud Intelligence & Protection</title>` + thẻ meta/OG + `RouteTitleUpdater` từng trang (`/protect`, `/workspace`, `/discovery`, `/investigation`, `/patterns`, `/report`), bổ sung ghi chú phân biệt hỗ trợ phân tích tại `CandidateDetail.tsx`.

---

## 2. Kết quả Kiểm thử & Kiểm chứng Hiện trạng (`2026-12-03`)

| Hạng mục | Phạm vi / Điều kiện | Kết quả | Bằng chứng |
|---|---|---|---|
| **Build & Package Audit** | `dotnet build ScamGraph.sln -m:1` + `dotnet list ScamGraph.sln package --vulnerable` | **`PASS` (`0` warnings, `0` errors, `0` CVEs)** | Tất cả 4 project `.NET 10` sạch lỗ hổng |
| **Backend Unit Tests** | `ScamGraph.UnitTests` (`mock` / offline) | **`34/34 PASSED`** (`0` failed, `0` skipped) | Gồm `ProductCompletionUnitTests` (`Option A+`, offline validation fixture, JSON schema guard) |
| **Backend Integration Tests (SQLite)** | `ScamGraph.IntegrationTests` (non-PG) | **`18/18 PASSED`** | Gồm `ProductCompletionIntegrationTests` (Guided Demo 15 mẫu + isolation + `0` AI; M5 ảnh `>64KB`, EXIF strip, dimension bomb, OTP leak block, flag off) |
| **Frontend Vitest + Build** | `src/scamgraph-web` (`test` & `tsc -b && vite build`) | **`17/17 PASSED` + Build OK** | Protect, Discovery, Dashboard, StatusBadges |
| **Playwright E2E (`V4 + V5`)** | `tests/e2e/scamgraph-v4.spec.ts` (frozen) + `scamgraph-v5.spec.ts` (`127.0.0.1:5095`, `AI__Mode=mock`) | **`7/7 PASSED` (`16.6s`)** | V4 E2E + V5 Protect/Mobile 6 viewports + Discovery + Workspace + Guided Demo V5 + M5 Image Upload/Review + `390×844` overflow=`false` |
| **M5 Vision Live Smoke** | `1` lượt Vision tới Google Gemini `gemini-3.5-flash-lite` | **`PASS_LIVE` (`HTTP 200`)** | [`docs/evidence/m5-vision-smoke.sanitized.json`](./evidence/m5-vision-smoke.sanitized.json) |
| **Live Gemini V5 Full Product Acceptance (Local Live Rehearsal)** | `scripts/v5-final-public-acceptance.mjs` (`127.0.0.1:5095`, Google Gemini Free Tier `gemini-3.5-flash-lite` + `gemini-embedding-001` `1536`d) | **`PASS` (6/6 nhóm checks đạt)** | [`docs/evidence/v5-local-live-acceptance.sanitized.json`](./evidence/v5-local-live-acceptance.sanitized.json) + 8 ảnh [`docs/screenshots/v5-final/`](./screenshots/v5-final/01-protect-home-desktop.png): Discovery surfaced `1` cụm `eSIM` (`bestSim=0.6728 < 0.75`), Draft → Approve `PAT-002` → Step 7 RAG match → M5 Image OCR `294` ký tự (`DEMO_ACCOUNT_IMG_CHECK01`) → Protect `Khoan chuyển tiền!` → Isolation `404` & CSRF `403` |
| **Local PostgreSQL (`REQUIRE_POSTGRES_TESTS=true`) & Local Docker Container** | Windows host tại phiên chốt cuối | **`BLOCKED`** | Engine Docker Desktop (`dockerDesktopLinuxEngine` / `C:\Program Files\Docker`) không tồn tại trên máy Windows hiện tại -> `7` test `REQUIRE_POSTGRES_TESTS` bị skip khi chạy cục bộ *(lưu ý: `M1–M4` trước đó từng pass `23/23` trên PG 17 trước khi Docker ngắt; migration `AddReportContentFingerprint` cần kiểm chứng khi deploy lên Neon)* |
| **Push lên `origin/upgrade/scamgraph-v5` & Nghiệm thu Live bản Render mới** | Triển khai `render.yaml` (`ImageInputEnabled=true`, `PatternCoverageThreshold=0.75`) | **`BLOCKED_ON_OWNER_PUSH`** | `git push` trong phiên agent không tương tác bị chặn vì thiếu chứng thực GitHub (`GCM_INTERACTIVE=never`). URL công khai [`https://scamgraph-v5.onrender.com/api/v1/health/ready`](https://scamgraph-v5.onrender.com/api/v1/health/ready) đang chạy `200 ready` trên commit staging trước (`80ca587`) |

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

1. **Đẩy nhánh đã hoàn tất lên GitHub (kích hoạt Render tự build & migration Neon PostgreSQL `AddReportContentFingerprint`):**
   ```powershell
   git push origin upgrade/scamgraph-v5
   ```
   *(Lưu ý: Kiểm tra trên Render Dashboard rằng `Features__ImageInputEnabled=true`, `Discovery__PatternCoverageThreshold=0.75`, `Discovery__AlgorithmVersion=complete-link-v2` đã áp dụng từ `render.yaml` nếu Blueprint không tự sync env).*
2. **Chạy 1 lần kiểm chứng live trên URL công khai sau khi Render hoàn tất deploy (~3–5 phút):**
   ```powershell
   $env:STAGING_URL = "https://scamgraph-v5.onrender.com"
   $env:OUT_JSON = "docs/evidence/v5-final-public-acceptance.sanitized.json"
   node scripts/v5-final-public-acceptance.mjs
   ```
3. **Đóng gói hồ sơ nộp bài M7:**
   - Xuất [`docs/V5_PUBLIC_DEMO_GUIDE.md`](./V5_PUBLIC_DEMO_GUIDE.md) ra **PDF tối đa 1 trang A4** có chứa URL công khai `https://scamgraph-v5.onrender.com`.
   - Tạo **Slide PDF (`≤ 10` trang)** và **Video demo sản phẩm thật (`≤ 3` phút)**.
   - Xuất sạch mã nguồn không gồm `.env` / `bin` / `obj` / `node_modules`:
     ```powershell
     git archive --format=zip --output=ScamGraph-V5-MoMoTechday.zip HEAD
     ```
