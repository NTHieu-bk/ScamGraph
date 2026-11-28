# Third-Party Disclosures, Open-Source Libraries & AI Tooling (`THIRD_PARTY.md`)

Khai báo trung thực toàn bộ thư viện mã nguồn mở, dữ liệu và công cụ AI được sử dụng trong quá trình xây dựng ScamGraph V4 theo yêu cầu bài nộp.

## 1. Backend NuGet Packages (.NET 10)
- `Microsoft.AspNetCore.App` (.NET 10.0 SDK) — MIT License
- `Npgsql.EntityFrameworkCore.PostgreSQL` (`9.0.4`) — PostgreSQL License
- `Pgvector.EntityFrameworkCore` (`0.3.0`) — MIT License
- `Microsoft.EntityFrameworkCore.Design` (`9.0.4`) — MIT License
- `Microsoft.EntityFrameworkCore.Sqlite` (`9.0.4`, test/local contingency) — MIT License
- `xunit` (`2.9.3`), `xunit.runner.visualstudio` (`3.0.2`), `Microsoft.NET.Test.Sdk` (`17.13.0`), `Microsoft.AspNetCore.Mvc.Testing` (`10.0.0`) — Apache-2.0 / MIT Licenses

## 2. Frontend npm Packages (`scamgraph-web`)
- `react` (`^19.0.0`), `react-dom` (`^19.0.0`) — MIT License
- `react-router-dom` (`^7.2.0`) — MIT License
- `@mui/material` (`^6.4.6`), `@mui/icons-material` (`^6.4.6`), `@emotion/react` (`^11.14.0`), `@emotion/styled` (`^11.14.0`) — MIT License
- Dev/Test: `typescript` (`~5.7.3`), `vite` (`^6.2.0`), `@vitejs/plugin-react` (`^4.3.4`), `vitest` (`^3.0.7`), `@testing-library/react` (`^16.2.0`), `@testing-library/jest-dom` (`^6.6.3`), `jsdom` (`^26.0.0`), `@playwright/test` (`^1.51.0`) — MIT / Apache-2.0 Licenses
- Fonts: `Be Vietnam Pro` & `Fira Code` (Google Fonts — SIL Open Font License 1.1)

## 3. Dữ liệu sử dụng (Tài sản tự xây dựng 100% tổng hợp)
- **100% dữ liệu tổng hợp trừu tượng (`evaluation/data/` và các preset trên giao diện)**:
  - `synthetic_reports_100.jsonl` + `support_pattern_cards.json` (`manifest.json`, v1 — 100 mẫu mô tả trừu tượng tiếng Việt).
  - `challenge_hard_v2.jsonl` + `support_pattern_cards_v2.json` (`manifest_v2.json`, v2 — 30 mẫu kiểm thử độ khó cao loại bỏ từ khóa gợi nhãn trực tiếp và tách biệt `groundTruthEvidencePeers` với `groundTruthCampaignPeers`).
  - `demo_refund_fixtures.json` (bộ mẫu minh họa trên giao diện demo).
- **Không sử dụng** dữ liệu khách hàng thật, danh sách đen nội bộ của bất kỳ tổ chức tài chính nào, hay kịch bản lừa đảo chi tiết có thể tái sử dụng để gây hại.

## 4. Công cụ AI hỗ trợ phát triển & vận hành
- **AI Runtime trong sản phẩm**: OpenAI REST API (`POST /v1/chat/completions` với `json_schema` `strict: true` và `POST /v1/embeddings`), cấu hình qua biến môi trường `AI__*`.
- **AI Coding Assistant hỗ trợ hiện thực & kiểm toán theo `IMPLEMENT.md` / `AUDIT_AND_FIX.md`**: Antigravity Coding Agent (hiện thực mã nguồn, EF Core migrations, bộ kiểm thử đơn vị/tích hợp/E2E và khung đánh giá thực nghiệm dưới sự giám sát và quy định kiến trúc của đội).

## 5. Rà soát cảnh báo phụ thuộc đã biết (Known Dependency Advisories)
- **Backend (`NU1903` transitive warning trong `Microsoft.EntityFrameworkCore.Sqlite 9.0.4`)**: Cảnh báo bắt nguồn từ gói phụ thuộc bắc cầu `SQLitePCLRaw.lib.e_sqlite3 2.1.10` chỉ dùng cho chế độ kiểm thử cục bộ `SqliteFallback`. Khi vận hành mục tiêu với `Database__Provider=Postgres` (`Npgsql.EntityFrameworkCore.PostgreSQL`), trình điều khiển SQLite không được kích hoạt. Đội giữ nguyên phiên bản EF Core `9.0.4` đồng bộ với `Npgsql 9.0.4` và `Pgvector.EntityFrameworkCore 0.3.0` theo chỉ thị không tự ý nâng cấp chuỗi phụ thuộc khi chưa kiểm chứng trên PostgreSQL thật.
- **Frontend (`npm` dev-only advisory trên cây `jsdom` / `vitest`)**: Chỉ nằm trong `devDependencies` phục vụ chạy kiểm thử component ngoại tuyến, **không** đi vào gói bundle tĩnh `dist/` phục vụ người dùng cuối.
