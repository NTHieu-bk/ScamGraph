# ScamGraph V5 — Kế hoạch & Đề xuất Hosting Staging HTTPS (`M1.5`: `V5_STAGING_HOSTING_PLAN.md`)

Ngày cập nhật: `2026-11-28`  
Trạng thái Gate **`G1`**: **`BLOCKED`** *(Chờ chủ dự án phê duyệt phương án hosting công khai HTTPS, cấp secret staging & hoàn tất External E2E)*  
Phạm vi tài liệu: Đề xuất triển khai thực tế với **mục tiêu chi phí AI & hạ tầng `\$0`** cho cuộc thi/chấm điểm; tài liệu này **không tự kích hoạt cloud billing**, không tạo tài khoản bên thứ ba và không sửa bất kỳ tham số AI/NGUỠNG V4 đã khóa.

---

## 1. Kiến trúc Triển khai Bắt buộc cho Staging (1 Replica API + PostgreSQL 17 `pgvector`)

```text
Internet Client (HTTPS :443)
        │
        ▼  TLS Termination + Reverse Proxy (PaaS Edge / Fly Proxy / Caddy)
┌─────────────────────────────────────────────────────────────────────────┐
│ scamgraph-api (1 REPLICA BẮT BUỘC — ASP.NET Core 10 + SPA wwwroot :8080) │
│  - AI__Mode=live (Google Gemini Free Tier: gemini-3.5-flash-lite        │
│    + gemini-embedding-001 @ 1536 dims)                                  │
│  - Security__RequireSecureCookies=true                                  │
│  - Features__ProtectEnabled=true, DiscoveryEnabled=true,                │
│    DashboardEnabled=true, ImageInputEnabled=false                       │
└──────────────────────────────┬──────────────────────────────────────────┘
                               │ Private Network / TLS (Ssl Mode=Require)
                               ▼
┌─────────────────────────────────────────────────────────────────────────┐
│ PostgreSQL 17 + pgvector >= 0.8                                         │
│  - Tự động áp dụng migration V4 + V5 (AddDiscoveryCandidates)           │
│  - Locking phối hợp: in-memory single-flight + PG FOR UPDATE            │
│  - KHÔNG mở cổng 5432 ra public Internet                                │
└─────────────────────────────────────────────────────────────────────────┘
```

> [!IMPORTANT]
> **Ràng buộc 1 Replica (`1` instance duy nhất):** `QuotaAndConcurrencyGuard` (slot phân tích đồng thời `Demo__MaxConcurrentInferences`, single-flight Discovery scan và single-flight tạo bản nháp) giữ khóa trên bộ nhớ tiến trình kết hợp với khóa hàng `FOR UPDATE` ở PostgreSQL (`WorkspaceLockHelper`). Khi triển khai staging công khai, **chỉ chạy đúng 1 replica/machine** cho `scamgraph-api` (ví dụ `fly deploy --ha=false`, Render `1` instance).

---

## 2. So sánh Phương án Hosting Công khai 2026 (Đối chiếu Giới hạn Thực tế)

| Phương án | Chi phí & Thẻ tín dụng | PostgreSQL 17 + `pgvector` | TLS / HTTPS tự động | Hành vi Ngủ / Cold Start & Rủi ro | Đánh giá cho ScamGraph V5 |
|---|---|---|---|---|---|
| **A. Render Free Web + Neon Serverless Postgres Free** *(Đề xuất `\$0` không thẻ)* | **Web:** `\$0` (không cần thẻ)<br>**DB:** `\$0` (không cần thẻ) | **Neon Free:** PG 17 + **`pgvector` tích hợp**, `1 GB` lưu trữ, `100 CU-hours/tháng`, **KHÔNG tự xóa sau 30 ngày** | `https://*.onrender.com` tự động qua edge proxy | Render Free ngủ sau `15 phút` idle (cold-start `~30–50 giây`); Neon scale-to-zero sau `5 phút` và wake `<1 giây` | **Khuyến nghị số 1 nếu yêu cầu `\$0` tuyệt đối & không dùng thẻ.** Chạy warm-up `scripts/staging-live-smoke.mjs` trước giờ chấm điểm để đánh thức container |
| **B. Fly.io (`sin`, `--ha=false`) + Neon Free Postgres** *(Đề xuất Always-On)* | ~`\$0–\$5/tháng` *(cần thẻ xác minh; gói Shared 1x 512MB thường vừa trong credit miễn phí nếu chỉ chạy 1 machine)* | Dùng **Neon Free PG 17 `pgvector`** qua `Ssl Mode=Require` để tránh tự vận hành PG volume | `https://*.fly.dev` + Let's Encrypt tự động | **Không ngủ (`always-on`)**, độ trễ thấp tại Singapore (`sin`); lưu ý **bắt buộc truyền `--ha=false`** vì mặc định Fly tạo 2 machine | **Khuyến nghị số 2 nếu ban tổ chức tự truy cập bất kỳ lúc nào không báo trước** |
| **C. VPS Linux sẵn có + Docker Compose + Caddy** | `\$0` nếu có sẵn VPS/domain (~`\$4–6/tháng` nếu thuê) | Chạy nguyên `pgvector/pgvector:pg17` trong `docker-compose.yml` | **Caddy** tự cấp Let's Encrypt (`reverse_proxy 127.0.0.1:8088`) | Không ngủ, chủ động 100%; cần mở UFW chỉ cổng `80/443`, khóa `5432` localhost | Tối ưu nếu chủ dự án đã có VPS & domain riêng |
| **Không chọn:** Render Free Postgres / Supabase Free làm DB chính | `\$0` | Có `pgvector` | Có TLS | **Render Free PG bị xóa vĩnh viễn sau `30 ngày`**; **Supabase Free tự tạm dừng sau `7 ngày` không có traffic** | Dễ mất DB hoặc gián đoạn ngay sát ngày trình bày |

### Đề xuất Chốt cho Chủ dự án (`M1.5`)
- **Lựa chọn mặc định `\$0` không phát sinh thanh toán:** **Render Free Web Service (Docker) + Neon Serverless Postgres Free Tier (`PostgreSQL 17` + `pgvector`)**, dùng ngay [`Dockerfile`](../Dockerfile) đã tích hợp build SPA + .NET 10 API.
- **Lựa chọn Always-On nếu có thẻ xác minh hợp lệ:** **Fly.io region `sin` (`--ha=false`, 1 Machine 512 MB) + Neon Free Postgres**, giữ nguyên cùng cấu hình biến môi trường bên dưới.

---

## 3. Hạch toán Quota Vật lý Gemini Free Tier (Chi phí AI `\$0.00`)

Cấu hình model khóa cố định (`AI__ChatModel=gemini-3.5-flash-lite`, `AI__EmbeddingModel=gemini-embedding-001`, `AI__EmbeddingDimension=1536`):

| Thao tác API / Trang | Chat Calls | Embedding Calls | Tổng Request Vật lý tới Gemini | Ghi nhận `global_quota_counters` |
|---|---|---|---|---|
| `GET /api/v1/dashboard/overview` (`/workspace`) | `0` | `0` | **`0`** | `0` |
| `POST /api/v1/discovery/scan` (`/discovery`) | `0` | `0` | **`0`** | `0` |
| Danh sách / Chi tiết báo cáo, điều tra, card (`GET`) | `0` | `0` | **`0`** | `0` |
| `POST /api/v1/reports/{id}/analyze` (`/protect`, `/report`) | `2` | `1` | **`3` calls** | `1` đơn vị logic |
| `POST .../discovery/candidates/{id}/create-draft` hoặc `POST /api/v1/patterns/drafts` | `1` | `0` | **`1` call** | `1` đơn vị logic |
| `POST /api/v1/patterns/{id}/versions/{vid}/approve` | `0` | `1` | **`1` call** | `1` đơn vị logic |

- Với giới hạn khuyến nghị trên public staging **`Demo__GlobalDailyRequestLimit=150`**, kịch bản xấu nhất toàn bộ lượt phân tích trong ngày chỉ chạm tối đa **`150 × (2 Chat + 1 Embed) = 300 Chat + 150 Embed = 450 requests vật lý/ngày`**, nằm hoàn toàn trong hạn mức Free Tier (`\$0.00`) và chống cạn kiệt quota khi link công khai.

---

## 4. Bộ Biến Môi trường `Production` Bắt buộc cho Staging

Tuyệt đối **không đưa giá trị thật vào Git**; chỉ nạp qua Secret Manager / Env của Render, Fly.io hoặc host VPS:

```env
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_HTTP_PORTS=8080

# 1. Database PostgreSQL 17 + pgvector (Neon / Cloud SSL)
Database__Provider=Postgres
ConnectionStrings__DefaultConnection=Host=<NEON_HOST>;Port=5432;Database=scamgraph;Username=<USER>;Password=<STRONG_PASSWORD>;Ssl Mode=Require

# 2. Gemini Free Tier (OpenAI-compatible endpoint — giữ cố định M1.4)
AI__Provider=OpenAI
AI__BaseUrl=https://generativelanguage.googleapis.com/v1beta/openai/
AI__ApiKey=<STAGING_GEMINI_API_KEY>
AI__ChatModel=gemini-3.5-flash-lite
AI__EmbeddingModel=gemini-embedding-001
AI__EmbeddingDimension=1536
AI__Mode=live

# 3. Bảo mật Cookie, Session & Entity HMAC (BẮT BUỘC sinh mới khác local)
Security__EntityHmacSecret=<RANDOM_>=32_BYTES_BASE64_OR_HEX>
Security__RequireSecureCookies=true

# 4. Feature Flags V5 (M2 Protect + M3 Discovery + M4 Workspace; M5 tắt)
Features__ProtectEnabled=true
Features__DiscoveryEnabled=true
Features__DashboardEnabled=true
Features__ImageInputEnabled=false

# 5. Chống lạm dụng & Bảo vệ Gemini Free Tier trên Public Demo
Demo__GlobalDailyRequestLimit=150
Demo__MaxConcurrentInferences=2
Demo__WorkspaceCreatesPerHourPerIp=20
Demo__MaxReportsPerDay=30
Demo__MaxAnalysesPer10Minutes=10
```

> [!NOTE]
> **Xác minh Forwarded Headers:** Trên Render/Fly.io/Caddy đứng sau TLS proxy, đảm bảo proxy chuyển tiếp header `X-Forwarded-Proto: https` để cookie `sg_session` (`HttpOnly; Secure; SameSite=Lax`) và `sg_csrf` (`Secure; SameSite=Lax`) được phát hành đúng thuộc tính `Secure`.

---

## 5. Phân biệt Health Readiness (`0` Token) và External E2E (`G1`)

| Hạng mục | Cách kiểm chứng | Chi phí Gemini | Mục đích |
|---|---|---|---|
| **Startup / Readiness** | `GET https://<staging-domain>/api/v1/health/live` & `GET https://<staging-domain>/api/v1/health/ready` | **`0` tokens / `0` calls** | Xác minh container sống, kết nối Neon PostgreSQL + `pgvector`, migration thành công, `AI__ApiKey` & `Security__EntityHmacSecret` hợp lệ |
| **External Staging Smoke** | `E2E_BASE_URL=https://<staging-domain> node scripts/staging-live-smoke.mjs` *(thêm `RUN_LIVE_ANALYZE=true` cho 1 lượt Protect live thật)* | `0` calls mặc định; tối đa `3` calls khi `RUN_LIVE_ANALYZE=true` | Kiểm tra từ **máy bên ngoài Internet**: TLS hợp lệ, cookie `sg_session`/`sg_csrf` có cờ `Secure` + `HttpOnly`, `/api/v1/dashboard/overview` & `/api/v1/discovery/candidates` trả `200`, không rò rỉ dữ liệu |
| **Full External E2E (`G1`)** | `E2E_BASE_URL=https://<staging-domain> npm --prefix src/scamgraph-web run test:e2e` | `<= 15` lượt demo (nếu chạy luồng live) hoặc test chuẩn | Xác minh end-to-end toàn bộ V4 (`/report`, `/investigation`, `/patterns`) + V5 (`/protect`, `/discovery`, `/workspace`) qua public HTTPS trước khi chuyển **`G1 = PASS`** |
