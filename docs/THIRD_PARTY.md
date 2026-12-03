# Third-Party Disclosures, Open-Source Libraries & AI Tooling (`THIRD_PARTY.md`)

Khai báo đầy đủ toàn bộ thư viện mã nguồn mở, tài sản dữ liệu tổng hợp và công cụ AI được sử dụng trong **ScamGraph V5** phục vụ hồ sơ dự thi MoMo Techday.

## 1. Backend NuGet Packages (.NET 10)
- `Microsoft.AspNetCore.App` (.NET 10.0 SDK) — MIT License
- `Npgsql.EntityFrameworkCore.PostgreSQL` (`9.0.4`) — PostgreSQL License
- `Pgvector.EntityFrameworkCore` (`0.3.0`) — MIT License
- `SkiaSharp` (`3.116.1`) & `SkiaSharp.NativeAssets.Linux.NoDependencies` (`3.116.1`) — MIT License *(giải mã & chuẩn hóa ảnh chụp màn hình an toàn trong RAM, gỡ EXIF/XMP/ICC)*
- `Microsoft.EntityFrameworkCore.Design` (`9.0.4`), `Microsoft.EntityFrameworkCore.Sqlite` (`9.0.4`) — MIT License
- `SQLitePCLRaw.lib.e_sqlite3` (`2.1.14`) — Apache-2.0 License *(đã nâng cấp loại bỏ CVE cũ; `dotnet list ScamGraph.sln package --vulnerable` báo **0** lỗ hổng)*
- `xunit` (`2.9.3`), `xunit.runner.visualstudio` (`3.0.2`), `Microsoft.NET.Test.Sdk` (`17.13.0`), `Microsoft.AspNetCore.Mvc.Testing` (`10.0.0`) — Apache-2.0 / MIT Licenses

## 2. Frontend npm Packages (`scamgraph-web`)
- `react` (`^19.0.0`), `react-dom` (`^19.0.0`), `react-router-dom` (`^7.2.0`) — MIT License
- `@mui/material` (`^6.4.6`), `@mui/icons-material` (`^6.4.6`), `@emotion/react` (`^11.14.0`), `@emotion/styled` (`^11.14.0`) — MIT License
- Dev/Test: `typescript` (`~5.7.3`), `vite` (`^6.2.0`), `@vitejs/plugin-react` (`^4.3.4`), `vitest` (`^3.0.7`), `@testing-library/react` (`^16.2.0`), `@testing-library/jest-dom` (`^6.6.3`), `jsdom` (`^26.0.0`), `@playwright/test` (`^1.51.0`) — MIT / Apache-2.0 Licenses
- Fonts: `Be Vietnam Pro` & `Fira Code` (Google Fonts — SIL Open Font License 1.1)

## 3. Tài sản Dữ liệu & Minh họa (100% Tổng hợp Tự tạo)
- `src/ScamGraph.Api/Features/Workspaces/Data/guided_demo_fixture_v5.json` (`15` báo cáo giả lập đã phân tích trước + `1` thẻ tri thức `PAT-001` cho Guided Demo 8 bước).
- `tests/fixtures/synthetic_chat_scam.png` (ảnh hội thoại lừa đảo giả lập chứa `DEMO_ACCOUNT_IMG_CHECK01` phục vụ kiểm thử M5 Image Intelligence).
- Bộ dữ liệu thực nghiệm tổng hợp V4 & V5 trong `evaluation/data/` (`synthetic_reports_100.jsonl`, `challenge_hard_v2.jsonl`, `discovery_v5.jsonl`, `prevention_v5.jsonl` và các file `support_pattern_cards*.json`).
- SVG favicon & minh họa nội bộ (`src/scamgraph-web/public/favicon.svg`, `ProtectShieldIllustration.tsx`).
- **Cam kết sạch dữ liệu:** Không sử dụng dữ liệu người dùng thật, danh sách đen nội bộ của ngân hàng/ví điện tử hay dữ liệu cào trái phép.

## 4. Công cụ & Mô hình AI Đã Sử dụng
- **AI Runtime trong sản phẩm (Kiến trúc Hybrid mặc định cho triển khai mới / Google Gemini):**
  - **Chat, Native Multimodal Extraction, Risk Assessment & Draft (`AnthropicMessages`):** `gemini-4-hydrogen` qua gateway `1gw.gwai.cloud/v1` *(lưu ý minh bạch: `gemini-4-hydrogen` là tên alias do gateway cung cấp, chưa xác minh danh tính model vật lý phía sau gateway)*; hoặc tương thích chuẩn `OpenAiChatCompletions` với Google `gemini-3.5-flash-lite`.
  - **Embeddings (`desc-v1`):** Google Gemini Developer API `gemini-embedding-001` (`1536` chiều).
- **Công cụ AI hỗ trợ phát triển phần mềm:** Antigravity Coding Agent (hỗ trợ viết mã nguồn, migration EF Core, kiểm thử tự động và rà soát kiến trúc dưới sự kiểm soát và phê duyệt trực tiếp của chủ dự án).

## 5. Rà soát Phụ thuộc Đã Xác minh
- **NuGet Runtime + Test Projects (`dotnet list ScamGraph.sln package --vulnerable`):** **`0` gói dễ bị tổn thương (0 vulnerable packages)**.
- **Frontend Production Bundle (`dist/`):** `vitest`/`jsdom`/`@playwright/test` chỉ nằm trong `devDependencies`, không đóng gói vào bundle phục vụ người dùng cuối.
