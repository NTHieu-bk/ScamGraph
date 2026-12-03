# ScamGraph V5 — AI Fraud Intelligence & Protection

> **Learn from every scam. Protect the next human.**
> *(Mỗi báo cáo lừa đảo hôm nay giúp bảo vệ người dùng tiếp theo kịp thời hơn.)*

**ScamGraph V5** là nền tảng AI chống lừa đảo tài chính gồm ba năng lực cốt lõi (**Protect · Discovery · Intelligence Workspace**), giúp người dùng cuối kiểm tra tin nhắn hoặc ảnh chụp màn hình đáng ngờ trước khi chuyển tiền, đồng thời giúp chuyên viên phát hiện thủ đoạn mới từ nhiều báo cáo, kiểm chứng bằng chứng trích dẫn nguồn và phát hành tri thức **Scam Pattern Card** có phiên bản phục vụ truy xuất RAG tức thời — **không cần huấn luyện lại mô hình**.

- **URL Demo Công khai (HTTPS):** [`https://scamgraph-v5.onrender.com`](https://scamgraph-v5.onrender.com) *(Render Free Docker + Neon Free PostgreSQL 17 `pgvector` + Google Gemini Free Tier)*
- **Hướng dẫn Ban Giám Khảo / Người dùng (1 trang A4):** [`docs/V5_PUBLIC_DEMO_GUIDE.md`](./docs/V5_PUBLIC_DEMO_GUIDE.md)
- **Báo cáo Hoàn thiện Sản phẩm:** [`docs/V5_PRODUCT_COMPLETION_REPORT.md`](./docs/V5_PRODUCT_COMPLETION_REPORT.md)

> **Lưu ý minh bạch & An toàn dữ liệu:** Đây là sản phẩm dự thi MoMo Techday / bản thử nghiệm kỹ thuật độc lập, không đại diện hay mô tả hệ thống nội bộ của bất kỳ tổ chức nào. Hệ thống chỉ dùng **dữ liệu tổng hợp giả lập đã ẩn danh** (`DEMO_ACCOUNT_*`, `DEMO_CONTACT_*`, `*.invalid`). Không nhập mật khẩu, mã OTP, số thẻ đầy đủ, CCCD hay thông tin cá nhân thật.

---

## 1. Năng lực Sản phẩm Cốt lõi (V5)

1. **ScamGraph Protect (`/protect`) — Khung Nhập Đa Phương Thức Thống Nhất & Native Multimodal Chat:**
   - Một khung nhập duy nhất theo trải nghiệm AI hiện đại hỗ trợ đầy đủ **3 tổ hợp đầu vào**: **chỉ văn bản**, **chỉ ảnh chụp màn hình**, hoặc **kết hợp văn bản + ảnh** (tối đa `4.000` ký tự và `1` ảnh `PNG`/`JPEG` tĩnh `≤ 2 MiB`, `≤ 4096×4096 px`, `≤ 12 MP`; hỗ trợ nút đính kèm, kéo-thả trực tiếp vào khung nhập và dán ảnh `Ctrl+V`).
   - **Native Multimodal Single-Submit (`POST /api/v1/protect/submit`):** Ảnh không được gửi đi khi chọn hay kéo-thả; chỉ sau khi người dùng xác nhận dữ liệu giả lập (đồng ý gửi tới nhà cung cấp AI bên ngoài) và bấm **`Kiểm tra với AI`**, backend mới giải mã đầy đủ có giới hạn đồng thời, xóa metadata EXIF/XMP/ICC trong RAM (**0** lưu ảnh gốc/base64), và gửi **trực tiếp ảnh sạch + ngữ cảnh người dùng trong cùng một yêu cầu Multimodal Chat Extraction** (hỗ trợ cả `AnthropicMessages` và `OpenAiChatCompletions`, không dùng chuỗi trung gian `Vision OCR → Plain Text`).
   - **Giữ nguyên toàn bộ đường ống tri thức ScamGraph:** `Text/Image → Multimodal Structured Extraction → Behavioral Descriptor (desc-v1) → Gemini Embedding (1536 dims) → Approved Pattern Card RAG → Risk Assessment (không gửi lại ảnh lần 2) → Protect Result`. Phân biệt rạch ròi trích dẫn văn bản người dùng nhập (`user_text`), văn bản AI đọc từ ảnh (`image_text`, chưa qua người dùng xác nhận) và **Quan sát trực quan từ ảnh** (`visualObservations`, không đánh đồng với trích dẫn văn bản).
2. **Hành trình Vụ việc mẫu Có hướng dẫn (`Guided Demo V5`, 8 bước):**
   - Ngay bên dưới khung nhập trên `/protect` (tác vụ phụ **`Khám phá vụ việc mẫu`**) hoặc trong menu **Demo**, người trải nghiệm có thể nạp nhanh **`15` báo cáo giả lập đã phân tích trước + `1` Pattern Card `PAT-001` đang hiệu lực (`0` lượt gọi AI)**, tách biệt và không ghi đè dữ liệu người dùng tự nhập.
   - Dẫn dắt xuyên suốt từ `Workspace` (`/workspace`) → `Quét Discovery` (`/discovery`) để tự phát hiện nhóm hành vi mới (`eSIM 5G`, `complete-link-v2`, ngưỡng bao phủ `0.75`) → Tạo bản nháp & Phê duyệt `PAT-002` (`/patterns`) → Quay lại `/protect` (Bước 7) thử biến thể eSIM chưa từng xuất hiện và quan sát cảnh báo RAG tức thời.
3. **Discovery & Intelligence Workspace (`/workspace`, `/discovery`, `/investigation`, `/patterns`):**
   - **Tách biệt nghiêm ngặt `Pattern Similarity` và `Campaign Evidence`**: Discovery nhóm báo cáo theo tương đồng hành vi văn bản (`pgvector` cosine), không kết luận danh tính hay đường dây; mọi liên kết trùng định danh (`DEMO_ACCOUNT_*` / `DEMO_DEC_*` HMAC theo workspace) phải qua chuyên viên kiểm chứng thủ công kèm lý do kiểm toán.
   - **Chống bịa đặt & Kiểm soát Human-in-the-loop**: Bản nháp (`draft_only`) không bao giờ tham gia RAG cho tới khi chuyên viên đối chiếu điều kiện loại trừ và bấm Phê duyệt (`approved`); hỗ trợ nâng cấp phiên bản (`superseded`) và thu hồi (`revoked`) tức thời nhưng vẫn giữ nguyên lịch sử trích dẫn cũ.

---

## 2. Kiến trúc, Công nghệ & Tài sản Sử dụng

| Thành phần | Công nghệ / Tài sản |
|---|---|
| Frontend (`src/scamgraph-web`) | React 19, TypeScript, Vite 6, Material UI 6, React Router 7 |
| Backend (`src/ScamGraph.Api`) | ASP.NET Core Web API (.NET 10 LTS), Modular Monolith, `ProblemDetails`, `SkiaSharp` `3.116.1` |
| Cơ sở dữ liệu | PostgreSQL 17 + `pgvector` (`Npgsql.EntityFrameworkCore.PostgreSQL` `9.0.4`, `Pgvector.EntityFrameworkCore` `0.3.0`), `SqliteFallback` chỉ cho dev/test |
| AI Engine | Native Multimodal Chat (`AnthropicMessages` qua `1gw.gwai.cloud` với alias `gemini-4-hydrogen` do gateway cung cấp, hoặc `OpenAiChatCompletions` Google `gemini-3.5-flash-lite`) + Google `gemini-embedding-001` (`1536` chiều) |
| Thư viện nguồn mở & AI Tooling | Chi tiết giấy phép và công cụ hỗ trợ (Antigravity Coding Agent) tại [`docs/THIRD_PARTY.md`](./docs/THIRD_PARTY.md) |
| Dữ liệu tổng hợp có sẵn | `100%` tổng hợp tự tạo: `evaluation/data/*`, `guided_demo_fixture_v5.json`, `tests/fixtures/synthetic_chat_scam.png` |

---

## 3. Hướng dẫn Cài đặt & Chạy Dự án Cục bộ

### 3.1. Docker Compose (PostgreSQL + pgvector + Web/API cùng Origin)
```powershell
Copy-Item .env.example .env
# Điền AI__ApiKey (Google AI Studio Gemini key; AI__EmbeddingApiKey/VisionApiKey dùng cùng key nếu cùng endpoint) và Security__EntityHmacSecret (>= 32 ký tự)
docker compose up --build -d
# Truy cập: http://localhost:8080 | Health: http://localhost:8080/api/v1/health/ready
```

### 3.2. Chạy Phát triển Cục bộ (.NET 10 + Vite)
```powershell
# 1. Đặt DATABASE hoặc dùng SqliteFallback cho dev nhanh (không cần Docker):
$env:ASPNETCORE_ENVIRONMENT="Development"
$env:Database__Provider="SqliteFallback"
$env:ConnectionStrings__DefaultConnection="Data Source=scamgraph_dev.db"
$env:AI__Mode="mock" # Hoặc AI__Mode="live" kèm AI__ApiKey=... để chạy Gemini thật
$env:Security__EntityHmacSecret="change-this-local-secret-32-chars-minimum"
dotnet run --project src/ScamGraph.Api/ScamGraph.Api.csproj --urls http://localhost:5080

# 2. Terminal thứ hai chạy Vite frontend:
npm --prefix src/scamgraph-web run dev
# Truy cập: http://localhost:5173
```

### 3.3. Kiểm thử Tự động (Clean Checkout) & Smoke Gateway Multimodal
```powershell
dotnet build ScamGraph.sln -m:1
dotnet test ScamGraph.sln -m:1 --no-build      # Unit + Integration (đặt REQUIRE_POSTGRES_TESTS=true + TEST_POSTGRES_CONNECTION để chạy thêm 7 PG suites)
npm --prefix src/scamgraph-web run test        # Vitest component tests
npm --prefix src/scamgraph-web run build

# Xác minh 1 lượt smoke native multimodal trên gateway AnthropicMessages (không lưu API key vào repo):
$env:AI__ApiKey="<YOUR_GATEWAY_API_KEY>"
$env:AI__BaseUrl="https://1gw.gwai.cloud/v1"
$env:AI__ChatModel="gemini-4-hydrogen"
node scripts/multimodal-gateway-smoke.mjs
```

---

## 4. Giới hạn Kỹ thuật Đã Ghi nhận

- **Vai trò Demo là mô phỏng cô lập theo Workspace (`24h`)**: Không thay thế hệ thống định danh nhân sự hoặc xác thực tài khoản ví/ngân hàng thật.
- **Cold-start & Free Tier Quota trên Public URL**: Render Free tự tạm ngủ sau `15 phút` không có truy cập (lần mở đầu mất ~`30–50 giây`); các thao tác nạp vụ việc mẫu, xem `/workspace` và bấm `Quét báo cáo` (`/discovery`) dùng **`0` lượt AI**, trong khi kiểm tra văn bản/ảnh/tạo nháp/phê duyệt áp dụng trần bảo vệ Free Tier hàng ngày.
- **Tài liệu liên quan khác**: [`docs/V5_PUBLIC_DEMO_GUIDE.md`](./docs/V5_PUBLIC_DEMO_GUIDE.md), [`docs/V5_PRODUCT_COMPLETION_REPORT.md`](./docs/V5_PRODUCT_COMPLETION_REPORT.md), [`docs/V5_STAGING_DEPLOYMENT_REPORT.md`](./docs/V5_STAGING_DEPLOYMENT_REPORT.md), [`docs/API.md`](./docs/API.md), [`docs/THIRD_PARTY.md`](./docs/THIRD_PARTY.md).
