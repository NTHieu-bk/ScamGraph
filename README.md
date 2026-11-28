# ScamGraph V4 — Adaptive Fraud Intelligence Workspace

> **Every scam report should make the next scam harder to succeed.**
> *(Mỗi báo cáo lừa đảo hôm nay phải góp phần khiến vụ lừa đảo tiếp theo khó thành công hơn.)*

**ScamGraph V4** là không gian làm việc chống gian lận thích ứng (Adaptive Fraud Intelligence Workspace) hỗ trợ chuyên viên vận hành rủi ro Fintech chuyển hóa từng báo cáo rời rạc thành **Scam Pattern Card** có phiên bản, có kiểm chứng con người (Human-in-the-loop) và có thể truy xuất ngay lập tức bằng **RAG** để cảnh báo cho các biến thể tiếp theo — **không cần huấn luyện lại (fine-tune) trọng số mô hình**.

> **Lưu ý minh bạch:** Đây là sản phẩm dự thi / bản thử nghiệm kỹ thuật độc lập, không phải mô tả hệ thống nội bộ của MoMo. Môi trường demo công khai chỉ chấp nhận **dữ liệu giả lập đã ẩn danh** (`DEMO_ACCOUNT_*`, `DEMO_CONTACT_*`, `*.invalid`). Không nhập thông tin cá nhân thật, mật khẩu, số thẻ hay mã OTP.

---

## 1. Giá trị nghiệp vụ cốt lõi (V4)

1. **Tách biệt nghiêm ngặt `Pattern Similarity` và `Campaign Evidence`**:
   - *Pattern Similarity*: Tìm kiếm vector ngữ nghĩa chính xác (`pgvector` cosine distance) trên mô tả hành vi trừu tượng (không chứa định danh thô). Điểm cosine trong `[-1, 1]` không phải xác suất lừa đảo và không tự động kết luận đường dây.
   - *Campaign Evidence*: Đối chiếu trùng khớp chính xác định danh giả lập bằng HMAC phân lập theo từng workspace (`shared_identifier`), loại trừ các định danh nền tảng chung và bắt buộc chuyên viên nhập lý do kiểm chứng có kiểm toán (`audit_events`).
2. **Vòng đời tri thức `Scam Pattern Card` có kiểm soát**:
   - AI đề xuất bản nháp (`draft`) từ các hồ sơ đã phân tích -> Chuyên viên chỉnh sửa cấu trúc hành vi, dấu hiệu nhận diện, **điều kiện loại trừ** và khuyến nghị phòng ngừa -> Phê duyệt nguyên tử (`approved`) tạo vector truy xuất RAG -> Hỗ trợ tạo phiên bản kế tiếp (`superseded`) hoặc thu hồi tức thời (`revoked`) mà vẫn bảo toàn lịch sử trích dẫn cũ.
3. **Chống báo nhầm & chống Prompt Injection**:
   - Mọi trích dẫn dấu hiệu (`quote`) và trích dẫn thẻ (`patternId + versionNo`) đều được backend đối chiếu trực tiếp với văn bản nguồn và danh sách thẻ active hợp lệ; bác bỏ hoàn toàn trích dẫn bịa đặt.
   - Khi thiếu căn cứ hoặc dịch vụ AI gặp sự cố, hệ thống trả về `insufficient_information` hoặc `failed` có nút thử lại — tuyệt đối không hiển thị nhãn “an toàn tuyệt đối”.

---

## 2. Kiến trúc & Công nghệ

| Thành phần | Công nghệ sử dụng |
|---|---|
| Frontend (`src/scamgraph-web`) | React 19, TypeScript, Vite 6, Material UI 6, React Router 7 |
| Backend (`src/ScamGraph.Api`) | ASP.NET Core Web API (.NET 10 LTS), Modular Monolith, ProblemDetails |
| Cơ sở dữ liệu | PostgreSQL 17 + `pgvector` (`Npgsql.EntityFrameworkCore.PostgreSQL` + `Pgvector.EntityFrameworkCore`, tự động áp dụng EF Core Migration `InitialPostgresSchema`), hỗ trợ contingency cục bộ `SqliteFallback` (`EnsureCreated`) chỉ cho môi trường dev/test khi thiếu Docker |
| Tích hợp AI | OpenAI-compatible Structured Outputs (`json_schema` `strict: true`) & Embeddings (mặc định Gemini Free Tier `gemini-3.5-flash-lite` + `gemini-embedding-001`, hỗ trợ cấu hình OpenAI), kiểm tra nghiêm ngặt `finish_reason`, schema, hữu hạn vector (`NaN`/`Infinity`/zero-norm) và hạn mức ngân sách ngày lưu DB (`global_quota_counters`) |
| Kiểm thử & Đánh giá | xUnit (`19` unit + `10` integration suites với đồng bộ hóa barrier), Vitest (`3` suites), Playwright E2E, `ScamGraph.EvalRunner` (bộ `v1` 100 mẫu + bộ `v2` 30 mẫu độ khó cao, tách biệt `Decided` / `Abstain` / `Error`, đối chứng công bằng `D_NO_CARDS` vs `D`) |

---

## 3. Hướng dẫn cài đặt & chạy dự án

### 3.1. Chạy bằng Docker Compose (Khuyến nghị — PostgreSQL + pgvector + cùng Origin)

1. Sao chép tệp cấu hình môi trường:
   ```powershell
   Copy-Item .env.example .env
   ```
2. Điền `AI__ApiKey` (mặc định cấu hình cho Google Gemini Developer API Free Tier với `gemini-3.5-flash-lite` và `gemini-embedding-001`; có thể đổi `AI__BaseUrl`/`AI__ChatModel`/`AI__EmbeddingModel` sang OpenAI nếu cần) và chuỗi bí mật ngẫu nhiên `Security__EntityHmacSecret` vào `.env`.
3. Khởi chạy toàn bộ stack:
   ```powershell
   docker compose up --build -d
   ```
4. Truy cập ứng dụng tại `http://localhost:8080` và kiểm tra sức khỏe tại:
   - `http://localhost:8080/api/v1/health/live`
   - `http://localhost:8080/api/v1/health/ready` (trả `200` chỉ khi DB kết nối thành công, không dùng mock và đã cấu hình đủ khóa AI + HMAC).

### 3.2. Chạy phục vụ phát triển cục bộ (Local Dev)

1. Khởi chạy PostgreSQL `pgvector` qua Docker (`docker compose up -d postgres`) — hoặc đặt `Database__Provider=SqliteFallback` và `ConnectionStrings__DefaultConnection="Data Source=scamgraph_dev.db"` nếu máy chưa bật Docker Engine.
2. Chạy Backend API (cổng `5080`):
   ```powershell
   $env:ASPNETCORE_URLS = "http://localhost:5080"
   $env:AI__ApiKey = "<YOUR_OPENAI_API_KEY>"
   $env:Security__EntityHmacSecret = "change-this-local-secret-32-chars"
   dotnet run --project src/ScamGraph.Api/ScamGraph.Api.csproj
   ```
   *(Nếu chỉ kiểm thử luồng UI/API tự động khi chưa có khóa OpenAI, đặt tường minh `$env:ASPNETCORE_ENVIRONMENT="Development"; $env:AI__Mode="mock"` — giao diện sẽ gắn nhãn cảnh báo `AI: Mock kiểm thử` rõ ràng).*
3. Chạy Frontend Vite (cổng `5173`, tự proxy `/api` sang `5080`):
   ```powershell
   npm --prefix src/scamgraph-web run dev
   ```

---

## 4. Chạy Kiểm thử & Thực nghiệm từ Clean Checkout

```powershell
# 1. Khôi phục phụ thuộc & biên dịch sạch (Clean Checkout)
dotnet restore ScamGraph.sln
dotnet build ScamGraph.sln --no-restore
npm --prefix src/scamgraph-web ci
npm --prefix src/scamgraph-web run test
npm --prefix src/scamgraph-web run build

# 2. Unit Tests & Integration Tests (Mặc định chạy nhanh trên SQLite contingency; đặt TEST_POSTGRES_CONNECTION để chạy thêm kiểm thử PostgreSQL + pgvector thật)
dotnet test ScamGraph.sln --no-build

# 3. Kiểm chứng Live AI Smoke (tối đa 5 lời gọi có kiểm soát khi đã cấp AI__ApiKey)
$env:AI__ApiKey = "<YOUR_OPENAI_API_KEY>"
dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --live-smoke

# 4. Thực nghiệm Baseline A ngoại tuyến (trên bộ v1 100 mẫu hoặc bộ thử thách v2 không gợi nhãn)
dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --dataset v1 --baseline A --split test
dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --dataset v2 --baseline A --split test

# 5. Thực nghiệm đầy đủ Baselines A, B, C, D_NO_CARDS, D (chạy validation khóa cấu hình trước, sau đó mới chạy test; yêu cầu AI__ApiKey thật)
dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --dataset v1 --baseline ALL --split validation
dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --dataset v1 --baseline ALL --split test
```

## 5. Giới hạn kỹ thuật đã xác minh (Known Limitations)

- **Chuyển vai trò trên Demo là mô phỏng (`Reporter` / `Analyst`)**: Mỗi trình duyệt được cấp một `Workspace` cô lập riêng phục vụ đánh giá sản phẩm trên dữ liệu giả lập; đây không phải hệ thống định danh nhân sự nội bộ.
- **Redaction dựa trên biểu thức chính quy là lớp bảo vệ nỗ lực tốt nhất (best-effort)**: Không thay thế quy trình ẩn danh hóa chuyên sâu của tổ chức tài chính; giao diện chặn gửi chuỗi nghi là OTP/thẻ và yêu cầu chỉ nhập dữ liệu giả lập.
- **Bộ giới hạn đồng thời (`MaxConcurrentInferences`) hoạt động theo tiến trình đơn (single-instance MVP)**, trong khi hạn mức ngân sách ngày toàn cục (`Demo__GlobalDailyRequestLimit`) được lưu bền vững nguyên tử trong bảng `global_quota_counters`.
- **Trạng thái nghiệm thu hiện tại (`docs/RELEASE_CHECKLIST.md`)**: Các bản vá mã nguồn, migration PostgreSQL, bảo mật/quota, đồng bộ hóa race condition và bộ đo thực nghiệm đã hoàn tất và vượt qua kiểm thử tự động cục bộ; các cổng chạy **AI thật (`R1`/`R3`), PostgreSQL container thật (`R1`) và triển khai HTTPS công khai (`R4`)** đang ở trạng thái `BLOCKED` chờ chủ dự án cấp `AI__ApiKey`, bật Docker Linux Engine và phê duyệt hạ tầng cloud.

Chi tiết thiết kế, API, báo cáo kiểm thử và danh mục bàn giao nằm trong thư mục [`docs/`](./docs/):
- [`docs/RELEASE_CHECKLIST.md`](./docs/RELEASE_CHECKLIST.md) — Trạng thái các cổng `R0`–`R5`, danh mục bài nộp và lệnh mở khóa tiếp theo.
- [`docs/DECISIONS.md`](./docs/DECISIONS.md) — Các quyết định kiến trúc (`ADR-001` – `ADR-009`) & tham số mặc định.
- [`docs/API.md`](./docs/API.md) — Đặc tả đầy đủ các endpoint `/api/v1` và bảng mã lỗi `ProblemDetails`.
- [`docs/TEST_REPORT.md`](./docs/TEST_REPORT.md) — Ma trận kết quả kiểm thử `T01`–`T23` và `R01`–`R20`.
- [`docs/IMPLEMENTATION_LOG.md`](./docs/IMPLEMENTATION_LOG.md) — Nhật ký lệnh thực thi và kết quả theo trình tự thời gian.
- [`docs/THIRD_PARTY.md`](./docs/THIRD_PARTY.md) — Khai báo thư viện mã nguồn mở, tài sản dữ liệu tổng hợp, cảnh báo phụ thuộc và công cụ AI.
- [`docs/DEMO.md`](./docs/DEMO.md) — Kịch bản demo 5 bước (3 phút) chứng minh sự thay đổi trước và sau khi phê duyệt Pattern Card.
