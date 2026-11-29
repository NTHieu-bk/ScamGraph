# ScamGraph V5 — Kế hoạch & Kiến trúc Triển khai Public Staging (`M1.5`: `V5_STAGING_HOSTING_PLAN.md`)

Ngày cập nhật: `2026-11-29`  
Trạng thái Gate **`G1`**: **`PASS` / `PASS_LIVE`** *(Đã triển khai thành công lên `https://scamgraph-v5.onrender.com` qua `M1.5E` và vượt qua External Smoke `M1.5F` + External Live E2E `M1.5G` tại [`docs/V5_STAGING_DEPLOYMENT_REPORT.md`](./V5_STAGING_DEPLOYMENT_REPORT.md))*  
Phương án đã được Chủ dự án chốt & triển khai: **Render Free Web Service (`1` Docker container, `512 MB` RAM, Singapore) + Neon Free PostgreSQL 17 (`pgvector`, `1 GB`) + Google Gemini Free Tier (`\$0`, giới hạn xác minh `15 RPM` / `250K TPM` / `500 RPD`)**.

---

## 1. Kiến trúc Triển khai Bắt buộc (1 Replica API + Neon PostgreSQL 17)

```text
Internet Client (HTTPS :443)
        │
        ▼  Cloudflare + Render Internal Router (Trusted RFC1918 Proxy Boundary)
┌─────────────────────────────────────────────────────────────────────────┐
│ scamgraph-v5 (Render Free Docker Web Service — 1 REPLICA BẮT BUỘC :8080)│
│  - Security__ProxyTrustMode=Render (CF-Connecting-IP / X-Forwarded-Proto)│
│  - Security__RequireSecureCookies=true (HttpOnly; Secure; SameSite=Lax) │
│  - DOTNET_GCHeapHardLimitPercent=75 (đo thực tế local 512MB: ~65 MiB)  │
│  - WorkspaceRetentionCleaner (dọn vật lý workspace quá hạn, giữ quota)  │
│  - AI__Mode=live (gemini-3.5-flash-lite + gemini-embedding-001)         │
│  - Features: Protect=true, Discovery=true, Dashboard=true, Image=false  │
└──────────────────────────────┬──────────────────────────────────────────┘
                               │ TLS Direct Connection (Ssl Mode=VerifyFull / Require)
                               ▼
┌─────────────────────────────────────────────────────────────────────────┐
│ Neon Free Serverless PostgreSQL 17 + pgvector                           │
│  - Auto-migrate V4 + V5 (AddDiscoveryCandidates) qua kết nối direct     │
│  - 1 GB lưu trữ miễn phí · 100 CU-hours/tháng · Scale-to-zero (<1s wake)│
└─────────────────────────────────────────────────────────────────────────┘
```

---

## 2. So sánh Phương án Hosting (Đã hiệu chỉnh Theo Tài liệu 2026)

| Tiêu chí | **Render Free Web + Neon Free PG 17** *(Đã chọn)* | **Fly.io + Neon Free PG 17** *(Dự phòng)* | **VPS riêng + Docker Compose + Caddy** |
|---|---|---|---|
| **Chi phí mục tiêu** | **`\$0`** *(không cần thẻ, không bật billing)* | **Có thể phát sinh phí** *(Free trial giới hạn 2 giờ máy ảo hoặc 7 ngày; không mặc định credit `\$5`/tháng always-on)* | `\$0` nếu có sẵn VPS (~`\$4–6`/tháng nếu thuê mới) |
| **PostgreSQL 17 + `pgvector`** | Neon Free: **`1 GB`**, `100 CU-hours/tháng`, không tự xóa sau 30 ngày *(tránh Render Free PG xóa sau 30 ngày và Supabase Free pause sau 7 ngày)* | Dùng chung Neon Free | `pgvector/pgvector:pg17` cục bộ |
| **Cold start & RAM** | **`512 MB` RAM**, `750 giờ/tháng`; ngủ sau `15 phút` không có traffic, cold-start ~30–60 giây | Tùy cấu hình (`--ha=false` nếu chạy 1 replica) | Không cold start |
| **Triển khai Single-Origin** | Dùng nguyên [`Dockerfile`](../Dockerfile) + [`render.yaml`](../render.yaml) (`healthCheckPath: /api/v1/health/ready`) | Dockerfile sẵn | Compose sẵn + cấu hình Caddy + UFW |

---

## 3. Tính toán Ngân sách Quota Gemini Thực tế (Phân biệt Calls, Retries & HTTP Attempts)

> [!IMPORTANT]
> Trong [`OpenAiProviderClient.cs`](../src/ScamGraph.Api/Infrastructure/Ai/OpenAiProviderClient.cs), `PostJsonWithBoundedRetryAsync` hỗ trợ tối đa `AI__MaxRetriesPerCall = 1` (tức **tối đa `2` HTTP attempts cho mỗi lần gọi provider** khi gặp `429` / `5xx` / timeout). **Không khẳng định `150` thao tác logic đồng nghĩa trần cứng `450` HTTP requests.**

| Thao tác API | Chat Calls (Chuẩn) | Embed Calls (Chuẩn) | **HTTP Attempts Tối đa** *(khi `MaxRetriesPerCall=1`, mỗi call retry 1 lần)* | Ghi nhận `global_quota_counters` |
|---|---|---|---|---|
| `GET /api/v1/dashboard/overview`, `POST /api/v1/discovery/scan`, GET list/detail | `0` | `0` | **`0`** | `0` |
| `POST /api/v1/reports/{id}/analyze` (`/protect`, `/report`) | `2` | `1` | **`4` Chat + `2` Embed = `6` attempts** | `1` đơn vị logic |
| `create-draft` (`/discovery/...` hoặc `/patterns/drafts`) | `1` | `0` | **`2` Chat attempts** | `1` đơn vị logic |
| `POST /api/v1/patterns/{id}/versions/{vid}/approve` | `0` | `1` | **`2` Embed attempts** | `1` đơn vị logic |

### Cấu hình Thận trọng Khởi điểm trên Public Staging (`render.yaml`)
- **`Demo__GlobalDailyRequestLimit=30`** *(tối đa `30` lượt AI logic/ngày → ở trạng thái chuẩn tối đa `60 Chat + 30 Embed = 90 calls`, ở kịch bản xấu nhất toàn bộ đều retry tối đa `120 Chat + 60 Embed = 180` HTTP attempts)*.
- **`Demo__GlobalDailyProviderAttemptLimit=180`** *(khóa cứng tổng số HTTP attempts gồm cả retry trong `QuotaAndConcurrencyGuard` trên ngày UTC; vượt ngưỡng trả HTTP `429 GLOBAL_DAILY_ATTEMPT_BUDGET_EXCEEDED`, tuyệt đối **không fallback sang mock**)*.
- **`Demo__MaxConcurrentInferences=1`**, **`Demo__MaxReportsPerDay=20`**, **`Demo__MaxAnalysesPer10Minutes=6`**, **`Demo__WorkspaceCreatesPerHourPerIp=5`**.
- **Lưu ý vận hành Quota:**
  - `global_quota_counters` bền vững qua container restart và workspace `Reset`, reset theo **ngày UTC (`00:00Z`)**. Trong khi đó, Google Gemini Developer API thường áp dụng hạn mức `RPM` / `TPM` / `RPD` theo chính sách Google AI Studio của project *(cần chủ dự án kiểm tra trực tiếp trên Google AI Studio trước khi mở rộng trần `30`)* và reset theo múi giờ Pacific Time.
  - Không chạy benchmark hoặc script test local dùng chung API key song song với phiên nghiệm thu công khai để tránh đụng giới hạn `RPM`/`RPD` của cùng project Gemini.

---

## 4. Ràng buộc Bảo mật Production (`M1.5C`) & Dọn Dữ liệu (`TTL`)

1. **Reverse Proxy Trust Boundary (`Security__ProxyTrustMode=Render`):**
   - [`RawPeerIpCaptureMiddleware`](../src/ScamGraph.Api/Infrastructure/Security/SecurityContextAndMiddleware.cs) chuẩn hóa IPv4-mapped IPv6 (`::ffff:10.x.x.x`) và lưu TCP peer gốc trước khi chạy `UseForwardedHeaders()`.
   - Khi `ProxyTrustMode=Render`, ứng dụng **chỉ tin cậy `X-Forwarded-Proto`, `CF-Connecting-IP` và `True-Client-IP` nếu kết nối socket xuất phát từ dải proxy nội bộ RFC1918 / loopback (`10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, `127.0.0.0/8`, `fc00::/7`)**. Yêu cầu giả mạo header trực tiếp từ IP công khai ngoài proxy bị bỏ qua hoàn toàn.
   - Đã kiểm thử bằng [`StagingReadinessIntegrationTests.cs`](../tests/ScamGraph.IntegrationTests/StagingReadinessIntegrationTests.cs): chặn spoof `CF-Connecting-IP` / `X-Forwarded-For`, bảo vệ cookie `Secure; HttpOnly; SameSite=Lax`, và cô lập đúng rate-limit tạo workspace theo từng `CF-Connecting-IP`.
2. **Guard Production Database & Secrets:**
   - Trong `Production`, kết nối PostgreSQL từ chối chuỗi kết nối rỗng hoặc mật khẩu mẫu `scamgraph_local_dev_only`, đồng thời `/api/v1/health/ready` trả `HTTP 503` nếu phát hiện `SqliteFallback`, thiếu extension `vector` trên `pg_extension`, hoặc còn pending migration.
   - Các bí mật (`ConnectionStrings__DefaultConnection`, `AI__ApiKey`, `Security__EntityHmacSecret`) giữ `sync: false` trong `render.yaml`, chỉ nạp trực tiếp trên Render Dashboard. Nên dùng **Direct Connection** của Neon (`ep-...`) thay vì URL `-pooler` để EF Core Migrate chạy ổn định với khóa giao dịch.
3. **Dọn dữ liệu vật lý Workspace hết hạn ([`WorkspaceRetentionCleaner.cs`](../src/ScamGraph.Api/Features/Workspaces/WorkspaceRetentionCleaner.cs)):**
   - Chạy nền mỗi `30` phút theo lô tối đa `20` workspace quá hạn (`ExpiresAt <= now - 15 phút`) trong transaction ngắn với `FOR UPDATE SKIP LOCKED`, bỏ qua workspace có phân tích `InFlight`, xóa theo đúng thứ tự FK con→cha. Tuyệt đối **không xóa workspace đang còn hạn** và **không chạm tới `global_quota_counters`**.

---

## 5. Quy trình Nghiệm thu Ngoài Internet (`M1.5F` & `M1.5G`) Trước khi Đóng `G1`

1. **External Smoke (`0` lượt Gemini mặc định):**
   `STAGING_URL=https://<render-app>.onrender.com node scripts/staging-live-smoke.mjs`
   - Kiểm tra `/health/live`, `/health/ready`, quét JS bundle không lộ secret, tạo 2 workspace độc lập, kiểm tra cookie `HttpOnly`/`Secure`/`SameSite=Lax`, CSRF `403`, Analyst RBAC `403`, cross-workspace `404`, `/dashboard/overview` & `/discovery/scan` (`0` AI). Thêm `RUN_LIVE_ANALYZE=true` để thử `1` lượt phân tích Protect thật.
2. **External Live E2E Acceptance (`M1.5G`):**
   `STAGING_URL=https://<render-app>.onrender.com node scripts/external-live-acceptance.mjs`
   - Kiểm tra cold-start + toàn bộ luồng consumer Protect, Discovery → Draft → Approve → Unseen Variant → Revoke, Workspace Dashboard & mobile `390×844` trong phạm vi ~8 thao tác AI.
