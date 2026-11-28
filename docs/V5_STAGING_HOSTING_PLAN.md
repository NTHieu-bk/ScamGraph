# ScamGraph V5 — Kế hoạch Chuẩn bị Staging HTTPS (`M1.5`: `V5_STAGING_HOSTING_PLAN.md`)

Ngày lập: `2026-11-28`  
Trạng thái Gate **`G1`**: **`BLOCKED`** *(Chờ chủ dự án phê duyệt phương án hosting công khai HTTPS & hoàn tất External E2E)*  
Phạm vi tài liệu: Tài liệu chuẩn bị kỹ thuật **không kích hoạt cloud billing**, không tạo tài khoản bên thứ ba và không triển khai lên môi trường công khai trước khi có phê duyệt.

---

## 1. Kiến trúc Triển khai Tối thiểu cho Staging (`Docker + PostgreSQL 17 + pgvector`)

Để vượt qua Gate **`G1` (`R4`: Public HTTPS & External E2E)** mà không làm thay đổi kiến trúc V4/V5 hiện tại:

```text
Internet Client (HTTPS :443)
        │
        ▼  TLS Termination + Reverse Proxy (PaaS Edge hoặc Caddy/Nginx)
┌────────────────────────────────────────────────────────┐
│ scamgraph-api (ASP.NET Core 10 + SPA wwwroot, :8080)   │
│  - AI__Mode=live (Gemini Free Tier / OpenAI)           │
│  - Security__RequireSecureCookies=true                 │
│  - Features__ProtectEnabled=true (M2),                 │
│    Features__DiscoveryEnabled=true (M3)                │
└───────────────────────────┬────────────────────────────┘
                            │ Private Network / SSL Postgres
                            ▼
┌────────────────────────────────────────────────────────┐
│ PostgreSQL 17 + pgvector >= 0.8 (pgvector/pgvector:17) │
│  - Migration tự động (Initial + AddDiscoveryCandidates)│
│  - KHÔNG expose cổng 5432 ra public Internet           │
└────────────────────────────────────────────────────────┘
```

---

## 2. So sánh các Phương án Hosting Phù hợp

| Tiêu chí | Phương án A: **Railway / Render** (Managed Docker + Postgres `pgvector`) | Phương án B: **Fly.io** (Docker MicroVM + Managed/Volume PG `pgvector`) | Phương án C: **VPS Linux riêng + Docker Compose + Caddy** |
|---|---|---|---|
| **TLS / Public HTTPS tự động** | Có sẵn (`*.up.railway.app` / `*.onrender.com`) | Có sẵn (`*.fly.dev` + Let's Encrypt tự động) | Có sẵn qua **Caddy** (`reverse_proxy 127.0.0.1:8088`, tự cấp chứng chỉ Let's Encrypt khi có domain/sub-domain) |
| **PostgreSQL 17 + `pgvector`** | Hỗ trợ image `pgvector/pgvector:pg17` trên Railway; Render có `pgvector` extension (cần kiểm tra PG version 16/17) | Hỗ trợ chạy container `pgvector/pgvector:pg17` hoặc Fly Postgres `pgvector` | Chủ động 100% dùng nguyên `docker-compose.yml` + `pgvector/pgvector:pg17` hiện có |
| **Chi phí ước tính cho Contest** | Có gói trial/hobby thấp (~`$5/tháng`); free tier Render sleep khi idle (`cold start` 30–60s) | Có ngưỡng miễn phí/trả theo giờ rất nhỏ nhưng thường yêu cầu thẻ xác minh | ~`$4–6/tháng` nếu thuê VPS nhỏ (hoặc `$0` nếu đã có máy chủ/domain sẵn) |
| **Rủi ro kỹ thuật chính** | Render free tier sleep có thể làm timeout request đầu; cần giữ DB không công khai | Cấu hình volume backup & private networking `6pn` cẩn thận | Cần bảo trì firewall (`UFW`: chỉ mở `80/443`, khóa `5432`) và tên miền A-record trỏ về VPS |
| **Khuyến nghị** | **Nhanh nhất để demo HTTPS** nếu có credit hobby nhỏ | Phù hợp nếu cần VM liên tục không sleep | **Tối ưu nhất nếu chủ dự án đã có sẵn VPS + domain** |

---

## 3. Checklist Biến Môi trường & Bảo mật Bắt buộc Trước khi Deploy Staging

Tuyệt đối **không dùng giá trị mặc định local**, **không đưa secret vào Git** và chỉ cấu hình qua Secret Manager / Env của nền tảng hosting:

1. **Database (`Postgres` bắt buộc, không fallback SQLite):**
   - `Database__Provider=Postgres`
   - `ConnectionStrings__DefaultConnection=Host=...;Port=5432;Database=scamgraph;Username=...;Password=<STRONG_UNIQUE_PASSWORD>;Ssl Mode=Require` (nếu qua mạng riêng cloud yêu cầu TLS).
   - Xác minh không mở port `5432` ra `0.0.0.0` công khai.
2. **AI Live Provider (`Gemini Free Tier` khóa cố định cho M1.4–M2):**
   - `AI__Provider=OpenAI`
   - `AI__BaseUrl=https://generativelanguage.googleapis.com/v1beta/openai/`
   - `AI__ApiKey=<GEMINI_API_KEY>` *(giữ mật tuyệt đối trong secret store)*
   - `AI__ChatModel=gemini-3.5-flash-lite`
   - `AI__EmbeddingModel=gemini-embedding-001`
   - `AI__EmbeddingDimension=1536`
   - `AI__Mode=live`
3. **Bảo mật Cookie, Session & Entity HMAC:**
   - `ASPNETCORE_ENVIRONMENT=Production`
   - `Security__EntityHmacSecret=<RANDOM_>=32_BYTES_BASE64_OR_HEX>` *(sinh mới riêng cho staging, khác hoàn toàn local)*
   - `Security__RequireSecureCookies=true` *(bắt buộc cho cookie `sg_session`/`sg_csrf` qua HTTPS)*
   - Xác nhận header `X-Forwarded-Proto=https` được reverse proxy truyền đúng nếu app chạy sau TLS terminator (`ForwardHeaders` / `UseForwardedHeaders`).
4. **Giới hạn chi phí & chống lạm dụng Demo công khai:**
   - `Demo__GlobalDailyRequestLimit` (ví dụ `200–500` để bảo vệ Gemini Free Tier RPD khi mở demo)
   - `Demo__MaxConcurrentInferences=2`
   - `Demo__WorkspaceCreatesPerHourPerIp=20`
   - `Demo__MaxReportsPerDay=30`, `Demo__MaxAnalysesPer10Minutes=10`
5. **Feature Flags & Tham số V5 (`M2` + `M3`):**
   - `Features__ProtectEnabled=true`
   - `Features__DiscoveryEnabled=true`
   - `Features__DashboardEnabled=false`
   - `Features__ImageInputEnabled=false`
   - Tham số M3 Discovery mặc định (có thể tinh chỉnh qua env): `Discovery__DefaultLookbackDays=7`, `Discovery__MaxReports=200`, `Discovery__MinClusterSize=3`, `Discovery__MaxClusterSize=10`, `Discovery__IntraClusterThreshold=0.78`, `Discovery__PatternCoverageThreshold=0.65`, `Discovery__MaxScansPer10Minutes=3`.
   - **Ghi chú vận hành M3 cho Staging:**
     - Khởi động API sẽ tự áp dụng migration `20261128130642_AddDiscoveryCandidates` lên PostgreSQL staging (chỉ thêm bảng mới, không sửa dữ liệu V4).
     - Khóa đồng thời scan/tạo bản nháp (`QuotaAndConcurrencyGuard`) chạy in-memory → triển khai staging chạy **1 replica** cho container `scamgraph-api` (đồng bộ với lớp khóa `FOR UPDATE` ở PostgreSQL).
     - `POST /api/v1/discovery/scan` tiêu tốn **0 lượt gọi LLM/Embedding**; `create-draft` gọi **1 lượt chat** sinh bản nháp và `approve` gọi **1 lượt embedding** tính vào quota ngày (`Demo__GlobalDailyRequestLimit`).

---

## 4. Quy trình Kiểm thử Ngoại tuyến/Ngoại biên (`External E2E`) Sau khi Lên Staging HTTPS

Chỉ sau khi 6 bước dưới đây chạy từ **máy bên ngoài (public Internet)** đạt `PASS` với URL HTTPS thật thì mới được phép chuyển Gate **`G1`** từ `BLOCKED` sang `PASS`:

1. `GET https://<staging-domain>/api/v1/health/live` → `HTTP 200` (kiểm tra chứng chỉ TLS hợp lệ, không cảnh báo self-signed).
2. `GET https://<staging-domain>/api/v1/health/ready` → `HTTP 200` (`{"status":"ready"}`, xác nhận DB + `pgvector` + AI key + HMAC secret sẵn sàng).
3. Kiểm tra header `Set-Cookie` từ `POST /api/v1/demo/workspaces`: `sg_session` phải có `HttpOnly; Secure; SameSite=Lax`, `sg_csrf` có `Secure`.
4. Chạy Playwright E2E với `E2E_BASE_URL=https://<staging-domain>` (`scamgraph-v4.spec.ts` + `scamgraph-v5.spec.ts`) từ máy ngoài LAN/localhost.
5. Kiểm tra log container xác nhận không có stack trace nội bộ, không rò rỉ `AI__ApiKey`, và `global_quota_counters` ghi nhận đúng trên PostgreSQL staging.
6. Dọn dữ liệu kiểm thử tạm nếu cần bằng nút `Đặt lại` hoặc tạo workspace mới sạch cho vòng chấm điểm/demo.
