# ScamGraph V5 — Báo cáo Triển khai Public Staging HTTPS (`M1.5H`: `V5_STAGING_DEPLOYMENT_REPORT.md`)

Ngày nghiệm thu staging ban đầu: `2026-11-29` *(Cập nhật Product Completion: `2026-12-03`)*  
URL Công khai HTTPS: **`https://scamgraph-v5.onrender.com`** *(cấu hình Hybrid mới cho lần triển khai tiếp theo trong [`render.yaml`](../render.yaml) sử dụng alias gateway `gemini-4-hydrogen` qua `https://1gw.gwai.cloud/v1` `AnthropicMessages` + `gemini-embedding-001` Google — đã xác minh smoke multimodal `PASS` tại [`m6-gateway-multimodal-smoke.sanitized.json`](./evidence/m6-gateway-multimodal-smoke.sanitized.json), chờ Owner chạy `git push origin upgrade/scamgraph-v5`, đồng bộ ENV trên Render Dashboard và nghiệm thu qua `scripts/v5-final-public-acceptance.mjs`)*  
Trạng thái Gate **`G1`**: **`CONDITIONALLY_ACCEPTED`** · Gate **`G6`**: **`PASS_PRODUCT_SCOPE`** *(nghiên cứu học thuật `DEFERRED_BY_OWNER`; báo cáo tổng kết tại [`V5_PRODUCT_COMPLETION_REPORT.md`](./V5_PRODUCT_COMPLETION_REPORT.md))* · Gate **`G7`**: **`BLOCKED`** *(chờ Owner push Render & M7 media)*

---

## 1. Thông số Hạ tầng & Cấu hình Thực tế Đã Triển khai

| Thành phần | Giá trị Thực tế | Bằng chứng / Ghi chú |
|---|---|---|
| **Public HTTPS URL** | `https://scamgraph-v5.onrender.com` | Chứng chỉ TLS Render hợp lệ; `/health/live` (`622–638 ms`), `/health/ready` (`107–278 ms`) trả `HTTP 200` |
| **Compute Hosting** | **Render Free Web Service** (Docker, `1` replica, `512 MB` RAM, Region **Singapore**, auto-sleep sau `15 phút` idle) | Khai báo trong [`render.yaml`](../render.yaml); container 512 MB đo tại rehearsal đạt `65.17 MiB / 512 MiB` (`12.73%`), ready `3507 ms` |
| **Database** | **Neon Free Serverless PostgreSQL `17` + `pgvector`** (`1 GB` storage, `100 CU-hours/tháng`, TLS Direct Connection) | `/api/v1/health/ready` xác nhận DB kết nối TLS, extension `vector` đã kích hoạt (`vectorExtensionReady=true`) và migration V4 + V5 hoàn tất (`migrationsApplied=true`) *(phiên bản minor patch cụ thể do Neon managed plane quản lý)* |
| **Git Branch & Commit Deploy** | Branch **`upgrade/scamgraph-v5`** · Code Commit **`80ca587`** | Blueprint [`render.yaml`](../render.yaml) trỏ `upgrade/scamgraph-v5` |
| **AI Provider & Models** | Google Gemini Developer API Free Tier (`https://generativelanguage.googleapis.com/v1beta/openai/`) | `AI__ChatModel=gemini-3.5-flash-lite`, `AI__EmbeddingModel=gemini-embedding-001`, `AI__EmbeddingDimension=1536`, `AI__Mode=live`, `TopK=5`, `MinimumSimilarity=0.65`, `AI__MaxRetriesPerCall=1` |
| **Quota AI Studio Đã Xác minh** | **`15 RPM` · `250K TPM` · `500 RPD`** *(cho `Gemini 3.5 Flash Lite`, reset theo `UTC-8`)* | Chủ dự án đối chiếu trực tiếp từ biểu đồ *Peak usage trends* Google AI Studio (`2026-11-29`) |
| **Quota & Bảo mật Staging Đang Bật** | `GlobalDailyRequestLimit=30`, `GlobalDailyProviderAttemptLimit=180`, `MaxConcurrentInferences=1`, `MaxReportsPerDay=20`, `MaxAnalysesPer10Minutes=6`, `WorkspaceCreatesPerHourPerIp=5` | `Security__RequireSecureCookies=true`, `Security__ProxyTrustMode=Render`, `Demo__EnableExpiredWorkspaceCleanup=true`, `Features__ImageInputEnabled=false` |

---

## 2. Kết quả External Staging Smoke (`M1.5F`, `0` lượt gọi Gemini)

Thực thi [`scripts/staging-live-smoke.mjs`](../scripts/staging-live-smoke.mjs) (`RUN_LIVE_ANALYZE=false`) từ máy ngoài localhost tới `https://scamgraph-v5.onrender.com`, lưu kết quả sạch tại [`docs/evidence/v5-staging-smoke.sanitized.json`](./evidence/v5-staging-smoke.sanitized.json):

- **Health & Readiness (`0` token):** `GET /api/v1/health/live` = `200` (`622 ms`), `GET /api/v1/health/ready` = `200` (`107 ms`, `{"status":"ready"}`).
- **Quét Bundle Frontend (`/` & `/assets/*.js`):** **`0` rò rỉ secret** (`AIzaSy`, `sk-proj-`, `EntityHmacSecret`, `DefaultConnection` đều âm tính).
- **Cookie & Session Schema (`WS-265B72`, `WS-AAB007`):**
  - `sg_session`: `HttpOnly = true`, `Secure = true`, `SameSite = Lax`.
  - `sg_csrf`: `HttpOnly = false`, `Secure = true`, `SameSite = Lax`.
  - `GET /api/v1/session` xác nhận `aiMode = "live"`, `role = "reporter"`, `features = { protectEnabled: true, discoveryEnabled: true, dashboardEnabled: true, imageInputEnabled: false }`.
- **Kiểm soát Truy cập, CSRF & Cô lập Cross-Workspace (`0` token):**
  - Thiếu / sai `X-CSRF-Token` bị từ chối **`403 CSRF_VALIDATION_FAILED`**.
  - Reporter gọi `/api/v1/dashboard/overview`, `/api/v1/discovery/candidates`, `/api/v1/discovery/scan`, `/api/v1/patterns` đều nhận **`403 ANALYST_ROLE_REQUIRED`**.
  - `WS-AAB007` (kể cả sau khi chuyển sang Analyst) đọc báo cáo của `WS-265B72` nhận **`404`**; DTO Reporter không chứa `extraction`, `entities`, `similarMatches`, `evidenceLinks`, `normalizedKeyHmac`.
  - Analyst đọc `GET /api/v1/dashboard/overview?days=7` (`totalReports=1, pendingReports=1, trendBuckets=7`) và `POST /api/v1/discovery/scan` (`0` lượt gọi AI) đều trả `200`.

---

## 3. Kết quả External Live Acceptance (`M1.5G`, Live Gemini + Neon trên `https://scamgraph-v5.onrender.com`)

Thực thi [`scripts/external-live-acceptance.mjs`](../scripts/external-live-acceptance.mjs) trên trình duyệt Edge headless nối thẳng domain HTTPS công khai (dữ liệu thô đã khử token tại [`docs/evidence/v5-staging-live-acceptance.sanitized.json`](./evidence/v5-staging-live-acceptance.sanitized.json)):

1. **Consumer Protect (`WS-FA940F`, Gemini Live):**
   - Gửi kịch bản lừa đảo tuyển CTV (`DEMO_TASK_STAGE_01`, `task-stage.invalid`): AI trả về `"Khoan chuyển tiền!"` (`status = analyzed`, `riskLevel = suspicious`), trích dẫn nguyên văn khớp `sourceTextRedacted` (`allGrounded = true`), `leakedKeys = []`, ngăn kéo Lịch sử hiển thị đúng.
2. **Discovery (`0` AI) → Pattern Card → Workspace → RAG → Revoke (`WS-FA940F`):**
   - Bổ sung 2 báo cáo lừa đảo CTV (`totalReports = 3`). Quét Discovery (`POST /api/v1/discovery/scan`, `0` lượt AI) quét `3/3` báo cáo (`cohesiveClusterCount = 0` do embedding `gemini-embedding-001` của 3 câu thực tế chưa vượt ngưỡng `0.78`; hệ thống đi đúng luồng dự phòng tại `/investigation`, không hardcode).
   - Tạo bản nháp **`PAT-001` (`draft_only`)**: kiểm chứng `/workspace` hiển thị `totalReports = 3, suspiciousReports = 3, evidenceCandidates = 1, activeCards = 0, draftVersions = 1` *(bản nháp chưa tham gia RAG)*.
   - Phê duyệt **`PAT-001 · v1`** (*"Giả mạo cộng tác viên thương mại điện tử yêu cầu nộp phí bảo đảm"*). Gửi biến thể mới chưa từng có trong nguồn (`DEMO_TASK_STAGE_99`, `"hoàn hoa hồng 22%"`) qua `/protect`: AI cảnh báo **`"Khoan chuyển tiền!"`**, khớp **`retrievalStatus = "matched"`** và hiển thị thẻ **`"Thủ đoạn tương tự"`**.
   - Thu hồi `PAT-001`: `/workspace` cập nhật ngay `activeCards = 0`, `draftVersions = 0`; kiểm tra lại báo cáo biến thể cũ dưới vai trò Reporter vẫn bảo toàn trích dẫn **`PAT-001 · v1`** với trạng thái **`cardCurrentStatus = "revoked"`** và `leakedKeys = []`.
3. **Mobile (`390×844`) & Proxy Client-IP Rate Limit trên Render:**
   - Kiểm tra mobile Drawer Workspace và `/protect` (`overflow <= 2px`) qua 8 ảnh chụp thực tế tại [`docs/screenshots/v5-staging/`](./screenshots/v5-staging/01-staging-protect-result-desktop.png):
     - [`01-staging-protect-result-desktop.png`](./screenshots/v5-staging/01-staging-protect-result-desktop.png) · [`02-staging-protect-history.png`](./screenshots/v5-staging/02-staging-protect-history.png)
     - [`03-staging-discovery-desktop.png`](./screenshots/v5-staging/03-staging-discovery-desktop.png) · [`04-staging-workspace-desktop.png`](./screenshots/v5-staging/04-staging-workspace-desktop.png)
     - [`05-staging-patterns-approved-desktop.png`](./screenshots/v5-staging/05-staging-patterns-approved-desktop.png) · [`06-staging-protect-rag-match-desktop.png`](./screenshots/v5-staging/06-staging-protect-rag-match-desktop.png)
     - [`07-staging-mobile-analyst-drawer.png`](./screenshots/v5-staging/07-staging-mobile-analyst-drawer.png) · [`08-staging-mobile-protect.png`](./screenshots/v5-staging/08-staging-mobile-protect.png)
   - Khi Context B (`WS_4`) mở cùng IP công khai sau 5 lần tạo workspace trong cửa sổ 1 giờ (`1` lần kiểm tra của Owner + `2` lần smoke + `1` lần chạy gián đoạn + `1` lần Context A), Render trả về **`HTTP 429 WORKSPACE_CREATE_RATE_LIMIT`** (đã xác nhận lại trực tiếp qua probe `POST /api/v1/demo/workspaces`). Điều này chứng minh trực tiếp `Security__ProxyTrustMode=Render` đọc đúng IP thật qua reverse proxy Cloudflare/Render; do hết hạn mức tạo workspace 5/giờ trên IP thử nghiệm, kịch bản benign/hợp lệ tại Context B chưa chạy trực tiếp trên bản Render (đã kiểm chứng trên Docker live + Gemini trước đó).

---

## 4. Hạn chế Đã Biết & Quy trình Xử lý Khẩn cấp / Rollback

- **Cold start Render Free:** Chưa ép khởi động lại container hay chờ ngủ 15 phút trong phiên nghiệm thu này; ở vận hành thực tế sau 15 phút không có truy cập, request đầu tiên có thể mất ~30–60 giây để Render đánh thức container. Khuyến nghị mở trước `/api/v1/health/ready` `1–2 phút` trước giờ trình bày MoMo Techday.
- **Phân biệt phạm vi quota qua restart (`M6.1`):** Bộ đếm **logical billable operations** (`global_quota_counters`) được lưu bền vững trong PostgreSQL qua mọi lần container restart/ngủ dậy, trong khi bộ đếm **physical HTTP attempts** (`ProviderAttemptSnapshot`, gồm cả retry) mang tính **cục bộ trong tiến trình (`CounterScopeIsProcessLocal = true`)** và có thể đặt lại khi container restart (nhưng vẫn bị chặn cận trên theo từng lượt logical trong DB). Tại [`render.yaml`](../render.yaml), đã bổ sung sẵn `AI__MinChatSpacingMs=4500` và `AI__MinEmbeddingSpacingMs=1000` (tách riêng pacing Chat `15 RPM` và Embedding `100 RPM`) cho lần deploy kế tiếp.
- **Tồn đọng M6.0 (đóng ở Chặng 4):** (1) Nâng cấp [`scripts/external-live-acceptance.mjs`](../scripts/external-live-acceptance.mjs) phân biệt rõ `PASS / FAIL / BLOCKED_BY_QUOTA / NOT_RUN` (tránh fallback `-1` khi đụng `429 WORKSPACE_CREATE_RATE_LIMIT`); (2) Bổ sung kiểm thử phân tích biến thể mới **sau khi revoke** trên public staging để chứng minh loại bỏ khỏi RAG context; (3) Đánh giá cụm Discovery và chuẩn bị demo onboarding cho Ban Giám Khảo.
- **Mức sử dụng tài nguyên đã đo:** Tại container Production local giới hạn `512 MB` + `DOTNET_GCHeapHardLimitPercent=75`, API khởi động sẵn sàng trong `3507 ms` và dùng `65.17 MiB` RAM (`12.73%`).
- **Quy trình Lockdown & Rollback trên Render Dashboard:**
  1. **Đóng băng AI khẩn cấp (không tắt web):** Đặt `Demo__GlobalDailyRequestLimit=0` trên Render Environment → container restart tự động; mọi endpoint trả `429 GLOBAL_DAILY_BUDGET_EXCEEDED`, `/workspace` & `/discovery/scan` vẫn xem được bình thường với `0` chi phí.
  2. **Xoay khóa nếu lộ nghi vấn:** Tạo mới `AI__ApiKey` trong Google AI Studio hoặc sinh `Security__EntityHmacSecret` mới, cập nhật trên Render Environment (chú ý HMAC mới chỉ áp dụng cho entity hash tạo sau thời điểm đổi).
  3. **Rollback phiên bản:** Trên Render Dashboard → tab *Events / Deploys* → chọn deploy ổn định trước đó và bấm **Rollback to this deploy** (hoặc **Suspend Web Service** để ngắt truy cập tức thì).
