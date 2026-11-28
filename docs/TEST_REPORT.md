# Báo cáo Kiểm thử & Xác minh Chấp nhận (`TEST_REPORT.md`)

> **Đính chính & Cập nhật Kiểm toán (`2026-11-27T17:43:31Z` — Session 2 theo `AUDIT_AND_FIX.md`):**
> - Phần 3 & Phần 4 bên dưới bổ sung kết quả tái kiểm định độc lập sau khi thực hiện `FIX-00`–`FIX-09`, sử dụng **duy nhất 6 nhãn trạng thái chuẩn**: `NOT_RUN`, `PASS`, `PASS_MOCK`, `PASS_LIVE`, `FAIL`, `BLOCKED`.
> - Lịch sử Phiên 1 (`2026-11-27`, Phần 1 & Phần 2) được giữ nguyên không chỉnh sửa; lưu ý các dòng ghi `PASS` trong tích hợp Phiên 1 thực thi trên `SqliteFallback` + `DeterministicMockAiServices`, do đó ở bảng chuẩn hóa Phần 3 được phân loại chính xác là `PASS_MOCK` (hoặc `PASS` nếu hoàn toàn độc lập với AI) và tách bạch với `BLOCKED` đối với PostgreSQL thật / OpenAI thật.

---

## Phần A — Lịch sử Phiên 1 (`2026-11-27`, giữ nguyên nguyên trạng)

Ngày thực hiện: `2026-11-27`

> Tuân thủ nguyên tắc trung thực thực nghiệm (`IMPLEMENT.md` §0, §10, §11): phân biệt rõ kiểm thử đã chạy thành công (`PASS`), kiểm thử chạy ở chế độ mock kiểm thử (`PASS (Test Mock)`), và kiểm thử yêu cầu khóa AI thực hoặc Docker Engine trên máy chủ (`NOT RUN / BLOCKED`).

---

## 1. Tóm tắt các bộ kiểm thử đã thực thi

| Hạng mục | Lệnh thực thi | Kết quả thực tế |
|---|---|---|
| Biên dịch toàn bộ Solution (.NET 10) | `dotnet build ScamGraph.sln --no-restore -m:1 -nr:false` | **PASS** (`0 Error(s)`) |
| Backend Unit Tests (xUnit) | `dotnet test tests/ScamGraph.UnitTests --no-build` | **PASS** (`7 / 7 passed`) |
| Backend Integration Tests (`T01`–`T21`) | `dotnet test tests/ScamGraph.IntegrationTests --no-build` | **PASS** (`5 / 5 suites passed`, bao phủ `T01`–`T21`) |
| Frontend Component Tests (Vitest) | `npm --prefix src/scamgraph-web run test` | **PASS** (`3 / 3 passed`) |
| Frontend Production Build (TS + Vite) | `npm --prefix src/scamgraph-web run build` | **PASS** (Code-split `vendor`, `mui`, `index` thành công) |
| Playwright E2E (`T22`, Mock AI) | `npx playwright test` (Headless Microsoft Edge + `ScamGraph.Api`) | **PASS** (`1 passed (12.4s)`) |
| Evaluation Runner — Baseline A (`test`) | `dotnet ScamGraph.EvalRunner.dll --baseline A --split test` | **PASS** (`F1=0.8254`, `FPR=0.4667`, `EvPairPrec=1.0000`) |
| Evaluation Runner — Guard Live AI (`B`) | `dotnet ScamGraph.EvalRunner.dll --baseline B --split test` | **PASS (Blocked safely — Exit Code 2, từ chối bịa điểm số khi thiếu `AI__ApiKey`)** |
| Live OpenAI Smoke (`T02`/`T09`/`T22` Live) | Cần biến môi trường `AI__ApiKey` hợp lệ | **NOT RUN (Blocked — máy chạy chưa cấu hình `AI__ApiKey`)** |
| PostgreSQL `pgvector` Container Smoke | `docker compose up -d postgres` | **NOT RUN (Blocked — Docker Desktop Linux Engine chưa bật trên máy Windows hiện tại; đã xác minh qua `SqliteFallback` + exact cosine contingency theo G4)** |

---

## 2. Ma trận Kiểm thử Chấp nhận (`T01` – `T23`)

| ID | Nội dung kiểm thử | Trạng thái | Bằng chứng xác minh |
|---|---|---|---|
| `T01` | Hai phiên trình duyệt độc lập không chia sẻ dữ liệu | **PASS** | `T01_T16_T17_Workspace_Isolation_Role_Auth_And_Csrf_Enforced` |
| `T02` | Gửi báo cáo giả lập mới, lưu DB & trích xuất/đánh giá | **PASS (Test Mock) / NOT RUN (Live AI)** | Integration test `T02` pass; Live OpenAI chờ cấp `AI__ApiKey` |
| `T03` | Quote không tồn tại trong nguồn bị loại bỏ an toàn | **PASS** | `ValidateAndGroundExtraction_Discards_Ungrounded_Quotes` |
| `T04` | Hành vi tương tự nhưng khác định danh giả lập | **PASS** | Xuất hiện ở `/similar`, 0 liên kết ở `/evidence` |
| `T05` | Trùng định danh giả lập đủ điều kiện trên 2 báo cáo khác nhau | **PASS** | Tạo 1 liên kết `candidate` (`shared_identifier`) kèm vị trí UTF-16 |
| `T06` | Định danh nền tảng chung (`DEMO_ACCOUNT_MOMO_SUPPORT`, `official.invalid`) | **PASS** | Cờ `isGenericExcluded = true`, không tạo liên kết giả |
| `T07` | Chuyên viên review `accepted`/`rejected` bắt buộc có lý do & audit | **PASS** | Lý do `< 5` ký tự trả `422`; hợp lệ lưu DB + `audit_events` |
| `T08` | Tạo bản nháp Pattern Card từ báo cáo đã phân tích | **PASS** | Trạng thái `draft_only`, không được truy xuất cho báo cáo mới |
| `T09` | Phê duyệt bản nháp cập nhật vector + con trỏ active nguyên tử | **PASS (Test Mock) / NOT RUN (Live AI)** | Báo cáo biến thể tiếp theo đổi từ `no_match` sang `matched` (`PAT-001 · v1`) |
| `T10` | Tạo Revision `v2` & phê duyệt thay thế `v1` | **PASS** | `v1` chuyển `superseded`; báo cáo cũ giữ nguyên snapshot `v1` |
| `T11` | Thu hồi Pattern Card đang hoạt động | **PASS** | Ngừng truy xuất ngay lập tức cho các báo cáo phân tích sau đó |
| `T12` | Benign Hard Negative có từ khóa tương tự + điều kiện loại trừ | **PASS** | Không gắn nhãn `suspicious`; không bao giờ hiển thị “an toàn tuyệt đối” |
| `T13` | Không có thẻ khớp hoặc AI timeout/lỗi | **PASS** | Lỗi nhà cung cấp chuyển trạng thái `failed` (`503`), không trả kết luận an toàn giả |
| `T14` | Mô hình AI bịa đặt mã tham chiếu Pattern Card không tồn tại | **PASS** | Bị bác bỏ với mã `AI_BOGUS_CITATION_REJECTED` |
| `T15` | Prompt injection nhúng trong nội dung báo cáo | **PASS** | Bỏ qua chỉ thị giả mạo, ghi nhận `untrusted_instruction_like_text_ignored` |
| `T16` | Vai trò Reporter gọi API của Analyst (`/patterns`, `/similar`) | **PASS** | Trả `403 Forbidden`; thiếu `X-CSRF-Token` trả `403 Forbidden` |
| `T17` | Truy cập chéo UUID giữa các Workspace khác nhau | **PASS** | Trả `404 Not Found`, không rò rỉ dữ liệu |
| `T18` | Đặt lại Workspace (`reset`) thu hồi phiên cũ & tăng `generation` | **PASS** | Dữ liệu cũ trả `404`, thế hệ tăng `Gen 2`, không xóa ngân sách AI toàn cục |
| `T19` | Gửi trùng `Idempotency-Key` & phê duyệt xung đột `revisionToken` | **PASS** | Báo cáo trả cùng `ReportId`; `revisionToken` cũ trả `409 Conflict` |
| `T20` | Vượt độ dài `>4000`, chứa OTP/thẻ, vượt hạn mức báo cáo ngày, 429 retry | **PASS** | Unit test retry `429` + Integration test `422` & `429` |
| `T21` | Khởi tạo DB mới & kiểm tra `/health/live`, `/health/ready` | **PASS** | `Production` thiếu `AI__ApiKey` trả `503` trên `/health/ready`, `200` trên `/health/live` |
| `T22` | Playwright E2E luồng đầy đủ trên trình duyệt thực | **PASS (Test Mock) / NOT RUN (Live AI)** | `ok 1 scamgraph-v4.spec.ts` (`12.4s` trên Headless Microsoft Edge); Live OpenAI chờ cấp `AI__ApiKey` |
| `T23` | Tái lập kết quả thực nghiệm Evaluation | **PASS (Baseline A) / NOT RUN (Live B-D)** | `evaluation/results/run-20261127-162040-a-test/metrics.json` với SHA-256 cố định |

---

## Phần B — Kết quả Tái kiểm định Sau Kiểm toán (`Session 2 — 2026-11-27T17:34Z..17:44Z UTC`)

### 3. Lệnh thực thi & Môi trường thực tế (Session 2)

| Bộ kiểm thử | Lệnh thực thi | Timestamp (UTC) | Commit | Môi trường / Provider | Trạng thái | Artifact / Kết quả |
|---|---|---|---|---|---|---|
| Clean Backend Build | `dotnet build ScamGraph.sln --no-restore -m:1 -nr:false` | `2026-11-27T17:43:28Z` | `e38af51`+ | `.NET 10.0.400` Windows | `PASS` | `0 Warning(s), 0 Error(s)` |
| Backend Unit Suite (`19` tests) | `dotnet test ScamGraph.sln --no-build` | `2026-11-27T17:35:10Z` | `b701807` | Offline / Fake HTTP (`xUnit`) | `PASS` | `19 / 19 passed` (`DomainAndPipelineUnitTests`, `AiAdapterContractTests`, `VectorSearchParityTests`, `EvaluationMetricsAndIntegrityTests`) |
| Backend Integration Suite (`10` suites) | `dotnet test ScamGraph.sln --no-build` | `2026-11-27T17:35:10Z` | `b701807` | `SqliteFallback` + Mock / Barrier Fake AI | `PASS_MOCK` | `10 / 10 passed` (`ScamGraphAcceptanceIntegrationTests`, `QuotaPrivacyAndConcurrencyTests`, `PostgresRealDbTests` no-op without `TEST_POSTGRES_CONNECTION`) |
| Frontend Unit Suite (`3` tests) | `npm --prefix src/scamgraph-web run test` | `2026-11-27T17:36:05Z` | `e38af51` | `Vitest 3.0.7` + `jsdom` | `PASS` | `3 / 3 passed` (`src/scamgraph-web/src/test/AppComponents.test.tsx`) |
| Frontend Production Build | `npm --prefix src/scamgraph-web run build` | `2026-11-27T17:36:30Z` | `e38af51` | `tsc -b && vite build` | `PASS` | Bundle tĩnh xuất sang `src/ScamGraph.Api/wwwroot/` (`0` lỗi TS) |
| Playwright E2E (`T22` + `FIX-08`) | `npx playwright test` (cùng `ScamGraph.Api` `127.0.0.1:5095`) | `2026-11-27T17:38:37Z` | `e38af51`+ | Headless MS Edge + `SqliteFallback` + `AI__Mode=mock` | `PASS_MOCK` | `1 passed (5.7s)` (`tests/e2e/scamgraph-v4.spec.ts`) |
| Docker Compose Syntax | `docker-compose.exe -f docker-compose.yml config --quiet` | `2026-11-27T17:40:40Z` | `e38af51` | Docker Compose CLI | `PASS` | Exit code `0` (`docker-compose.yml`) |
| Eval v2 — Rule Baseline A (`test`) | `dotnet ScamGraph.EvalRunner.dll --dataset v2 --baseline A --split test` | `2026-11-27T17:43:29Z` | `e38af51`+ | Offline Deterministic Rules | `PASS` | `DecidedF1=0.2500`, `EvPairF1=1.0000` (`evaluation/results/run-20261127-174329-v2-a-test-live/`) |
| Eval v2 — Pipeline Parity (`validation`) | `dotnet ScamGraph.EvalRunner.dll --dataset v2 --baseline ALL --split validation --ai-mode mock_smoke` | `2026-11-27T17:43:31Z` | `e38af51`+ | Offline `DeterministicMockAiServices` | `PASS_MOCK` | `evaluation/results/run-20261127-174331-v2-all-validation-MOCK-SMOKE/` (chỉ kiểm chứng luồng code, không phải điểm AI thật) |
| Live OpenAI Smoke (`--live-smoke`) | `dotnet ScamGraph.EvalRunner.dll --live-smoke` | `2026-11-27T17:34:10Z` | `b701807` | Live OpenAI (`AI__ApiKey` unset) | `BLOCKED` | Exit code `2` — thiếu `AI__ApiKey` trên máy chạy |
| PostgreSQL `pgvector` Container & Build | `docker info` / `docker compose up -d postgres` | `2026-11-27T17:08:00Z` | `bdbb657` | Docker Desktop Windows | `BLOCKED` | `open //./pipe/dockerDesktopLinuxEngine: The system cannot find the file specified` |

### 4. Chuẩn hóa trạng thái `T01` – `T23` theo Từ vựng Kiểm toán (`AUDIT_AND_FIX.md` §0)

| ID | Trạng thái Chuẩn (Mock/SQLite) | Trạng thái Chuẩn (Live AI / Postgres thật) | Ghi chú giới hạn |
|---|---|---|---|
| `T01`, `T03`, `T06`, `T07`, `T14`, `T16`, `T17`, `T21` | `PASS` | `BLOCKED` (riêng phần DB Postgres thật) | Logic cô lập phiên, CSRF, grounding quote (kể cả từ chối quote trùng lặp mơ hồ), lọc citation bịa và `/health/ready` không phụ thuộc LLM thật; cần chạy lại trên PostgreSQL thật khi mở Docker. |
| `T02`, `T04`, `T05`, `T08`, `T09`, `T10`, `T11`, `T12`, `T13`, `T15`, `T18`, `T19`, `T20`, `T22` | `PASS_MOCK` | `BLOCKED` | Đã kiểm chứng toàn bộ hợp đồng API, DB transaction, redaction, quota và UI trên `SqliteFallback` + Mock/Fake AI; phần gọi mô hình OpenAI thật và PostgreSQL `pgvector` thật đang `BLOCKED`. |
| `T23` | `PASS` (Baseline A `v1` & `v2`) / `PASS_MOCK` (`mock_smoke` parity) | `BLOCKED` (Live `B`, `C`, `D_NO_CARDS`, `D`) | Kết quả Baseline A có manifest SHA-256 cố định; các baseline gọi LLM thật từ chối chạy giả mạo khi thiếu `AI__ApiKey`. |

### 5. Ma trận Hồi quy Bổ sung (`R01` – `R20`, `AUDIT_AND_FIX.md` §12)

| ID | Nội dung kiểm thử | Trạng thái | Môi trường đã chạy | Bài kiểm thử / Lệnh & Artifact tương đối | Giới hạn còn lại |
|---|---|---|---|---|---|
| `R01` | Clean checkout build & test | `PASS` | Local `.NET 10` + `Node 25` | `dotnet build ScamGraph.sln --no-restore` (`0` cảnh báo, `0` lỗi), `dotnet test ScamGraph.sln --no-build` (`29/29`), `npm --prefix src/scamgraph-web run test` (`3/3`) & `run build` | Chưa chạy trong container Linux do Docker Engine tắt (`R18`). |
| `R02` | AI adapter contracts | `PASS` | Fake `HttpMessageHandler` (`xUnit`) | `tests/ScamGraph.UnitTests/AiAdapterContractTests.cs` (`7/7`: refusal `422`, truncated `length` `503`, `content_filter` `422`, malformed JSON, thiếu trường schema, sai chiều vector / `NaN` / zero-norm, vượt `MaxResponseBytes`, retry đơn có giới hạn trên `429`/`5xx`, hủy `CancellationToken` tức thì) | Chỉ chứng minh adapter xử lý đúng hợp đồng HTTP; không thay thế `R03`. |
| `R03` | AI thật cho mọi thao tác | `BLOCKED` | Live OpenAI | `dotnet ScamGraph.EvalRunner.dll --live-smoke` -> Exit code `2` (`evaluation/runner/Program.cs`) | Chờ chủ dự án cấu hình `AI__ApiKey` hợp lệ. |
| `R04` | Vector exact search parity | `BLOCKED` | C# Unit (`PASS`) / PostgreSQL (`BLOCKED`) | `tests/ScamGraph.UnitTests/VectorSearchParityTests.cs` (`2/2 PASS` kiểm tra cosine known-answer, ngưỡng, lọc `Dimension`, `WorkspaceId`, `Model`, `DescriptorVersion`, tie-break); `tests/ScamGraph.IntegrationTests/PostgresRealDbTests.cs` | Chưa đối chiếu trực tiếp toán tử `<=>` (`CosineDistance`) trên PostgreSQL `pgvector` thật do thiếu `TEST_POSTGRES_CONNECTION`. |
| `R05` | Schema + lifecycle trên PostgreSQL | `BLOCKED` | EF Migration (`PASS`) / PostgreSQL (`BLOCKED`) | `src/ScamGraph.Api/Infrastructure/Persistence/Migrations/20261127173236_InitialPostgresSchema.cs` + `PostgresRealDbTests.cs` | Chờ bật Docker PostgreSQL 17 để thực thi `MigrateAsync()`, kiểm tra ràng buộc khóa ngoại, filtered unique index và rollback thật. |
| `R06` | Quota trên mọi nhánh AI | `PASS_MOCK` | Fake Counting Provider + SQLite DB | `QuotaPrivacyAndConcurrencyTests.R06_All_Billable_Ai_Routes_Including_ApproveDraft_Enforce_Persisted_Quota_Before_Provider_Call` (`tests/ScamGraph.IntegrationTests/QuotaPrivacyAndConcurrencyTests.cs`) | Kiểm chứng đủ `Analyze`, `Draft`, `Revision`, **`ApproveDraft`**, giữ nguyên bộ đếm `global_quota_counters` qua `reset` và khởi động lại tiến trình; semaphore đồng thời giới hạn trong 1 instance. |
| `R07` | Isolation / Role / CSRF | `PASS` | API Integration + Headless Edge | `T01_T16_T17_Workspace_Isolation_Role_Auth_And_Csrf_Enforced` + `tests/e2e/scamgraph-v4.spec.ts` (banner mô phỏng vai trò + xóa cookie `401` tự tạo phiên cô lập mới) | Cần xác minh thêm cờ cookie `Secure` sau reverse-proxy HTTPS thật ở `R18`. |
| `R08` | Privacy & output validation | `PASS_MOCK` | Fake Provider + Unit/Integration | `QuotaPrivacyAndConcurrencyTests.R08_Canary_Pii_Is_Redacted_Everywhere_Including_Audit_Reasons_And_Descriptors` + `DomainAndPipelineUnitTests` (loại bỏ quote mơ hồ/không tồn tại và citation giả) | Cần chạy thêm kiểm thử an toàn trên mô hình thật khi mở khóa `R03`. |
| `R09` | Parallel analyze / idempotency | `BLOCKED` | SQLite Barrier (`PASS_MOCK`) / Postgres (`BLOCKED`) | `QuotaPrivacyAndConcurrencyTests.R09_R10_Parallel_Analyze_Idempotency_And_Concurrent_Approve_Enforce_Single_Active_Invariants` (đồng bộ bằng `TaskCompletionSource`, tối đa 1 `in_flight`) | Đã pass trên SQLite với barrier thật; bắt buộc chạy lại trên PostgreSQL thật khi có `TEST_POSTGRES_CONNECTION`. |
| `R10` | Concurrent pattern changes | `BLOCKED` | SQLite Barrier (`PASS_MOCK`) / Postgres (`BLOCKED`) | `QuotaPrivacyAndConcurrencyTests.R09_R10_...` (2 yêu cầu `approve` song song cùng bản nháp -> đúng 1 `200`, 1 `409`, tối đa 1 `ActiveVersionId`) | Bắt buộc chạy lại trên PostgreSQL thật khi có `TEST_POSTGRES_CONNECTION`. |
| `R11` | Reset during inference | `BLOCKED` | SQLite Barrier (`PASS_MOCK`) / Postgres (`BLOCKED`) | `QuotaPrivacyAndConcurrencyTests.R11_R12_R13_Reset_During_Inference_Revoke_During_Assessment_And_Cancellation_Recovery` (`reset` khi đang inference trả `409 WORKSPACE_GENERATION_CHANGED`, không ghi dữ liệu thế hệ cũ) | Bắt buộc chạy lại trên PostgreSQL thật khi có `TEST_POSTGRES_CONNECTION`. |
| `R12` | Revoke during assessment | `BLOCKED` | SQLite Barrier (`PASS_MOCK`) / Postgres (`BLOCKED`) | `QuotaPrivacyAndConcurrencyTests.R11_R12_R13_...` (thu hồi thẻ khi đang `AssessAsync` tự chạy lại đánh giá 1 lần không trích dẫn thẻ đã thu hồi, bảo toàn snapshot báo cáo cũ) | Bắt buộc chạy lại trên PostgreSQL thật khi có `TEST_POSTGRES_CONNECTION`. |
| `R13` | Cancellation / recovery | `BLOCKED` | SQLite Barrier (`PASS_MOCK`) / Postgres (`BLOCKED`) | `QuotaPrivacyAndConcurrencyTests.R11_R12_R13_...` (hủy `CancellationToken` dọn ngay `InFlight = false` với mã `ANALYSIS_CANCELLED`, cho phép phân tích lại thành công và không để attempt cũ ghi đè) | Bắt buộc chạy lại trên PostgreSQL thật khi có `TEST_POSTGRES_CONNECTION`. |
| `R14` | Metric edge cases | `PASS` | Offline (`xUnit`) | `tests/ScamGraph.UnitTests/EvaluationMetricsAndIntegrityTests.cs` (`R14_*`: confusion matrix known-answer, all-abstain, all-error, không có mẫu dương -> `N/A`, khử trùng lặp cặp vô hướng, loại peer ngoài split) | Không phụ thuộc AI/DB. |
| `R15` | Dataset / split integrity | `PASS` | Offline (`xUnit`) | `EvaluationMetricsAndIntegrityTests.R15_*` + `evaluation/data/manifest.json` (`v1`) + `evaluation/data/manifest_v2.json` (`v2`) | Cả `v1` và `v2` là dữ liệu tổng hợp trừu tượng, không đại diện tỷ lệ gian lận thực tế ngoài đời. |
| `R16` | Benchmark parity / ablation | `PASS_MOCK` | Offline `EvalRunner` (`mock_smoke`) | `evaluation/results/run-20261127-174331-v2-all-validation-MOCK-SMOKE/` (`pairedAblationReusedExtractionAndEmbedding: true`, dùng chung `ValidateAndGroundExtraction`, `DescriptorBuilder`, `ValidateAssessmentOutput`) | Kết quả so sánh năng lực mô hình thật (`D` vs `D_NO_CARDS` / `B` / `C`) đang `BLOCKED` chờ `AI__ApiKey`. |
| `R17` | Live end-to-end V4 | `BLOCKED` | Browser Mock (`PASS_MOCK`) / Live (`BLOCKED`) | Mock E2E: `tests/e2e/scamgraph-v4.spec.ts` (`1 passed, 5.7s`); Live DB + Live AI E2E chưa chạy | Chờ mở khóa đồng thời `FIX-01` (`AI__ApiKey`) và `FIX-02` (PostgreSQL). |
| `R18` | Docker deploy & HTTPS URL | `BLOCKED` | Local Compose CLI (`PASS`) / Cloud (`BLOCKED`) | `.dockerignore` + `docker-compose.yml` (`config --quiet` exit `0`); chưa build image Linux và chưa deploy cloud | Chờ bật Docker Desktop Linux Engine và cấp môi trường hosting HTTPS được phép. |
| `R19` | Hard negative / unknown | `PASS_MOCK` | Mock AI (`PASS_MOCK`) / Live (`BLOCKED`) | `T12` + `tests/e2e/scamgraph-v4.spec.ts` + mẫu âm tính khó/ngắn trong `evaluation/data/challenge_hard_v2.jsonl` | Đánh giá phản ứng thật của LLM trên hard negative chờ `AI__ApiKey` (`R03`/`R17`). |
| `R20` | Cost / usage & failures | `PASS_MOCK` | Fake HTTP + `EvalRunner` | `OpenAiProviderClient` & `evaluation/results/run-20261127-174331-v2-all-validation-MOCK-SMOKE/metrics.json` (tách `setupEmbeddingTokens`, `reportPromptTokens`, `reportCompletionTokens`, `reportEmbeddingTokens`; ghi `"N/A"` khi chưa cấu hình `EVAL_PRICE_*`) | Đo chi phí USD thực tế trên tập test chờ `AI__ApiKey` và đơn giá xác nhận theo ngày chạy. |
