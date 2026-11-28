# ScamGraph V5 — Test & Verification Report (`V5_TEST_REPORT.md`)

Updated: `2026-11-28T06:02:00Z` (UTC)  
Commit: `385e314` (branch `upgrade/scamgraph-v5`, branched from `main` `7e708a5`)  
Status Vocabulary: `NOT_RUN`, `BLOCKED`, `PASS`, `PASS_MOCK`, `PASS_LIVE`, `FAIL`, `DEFERRED`

> Lưu ý trung thực: Không chỉnh sửa lịch sử kiểm thử V4 trong [`docs/TEST_REPORT.md`](./TEST_REPORT.md). Mọi bài kiểm thử bỏ qua do thiếu môi trường PostgreSQL thật hoặc `AI__ApiKey` đều được ghi rõ `BLOCKED` và từ commit `8614ec7` được đánh dấu `SKIP` / `FAIL` bằng `[PostgresFact]`, tuyệt đối không tính là `PASS`.

---

## 1. Kết quả Kiểm thử M1.0 – M1.2 (`2026-11-28`)

| Hạng mục | Lệnh thực thi | Exit Code | Môi trường | Kết quả thực tế | Trạng thái |
|---|---|---|---|---|---|
| M1.0 Git Checkpoint | `git switch -c upgrade/scamgraph-v5` + `git show --stat 7e708a5` | `0` | Git local | Tạo nhánh sạch từ `7e708a5`, `.env` không nằm trong commit, `main` nguyên vẹn | `PASS` |
| M1.1 Compose Loopback Config | `docker compose config -q` | `0` | Docker Compose CLI | Binding `127.0.0.1:5432:5432` hợp lệ | `PASS` |
| M1.1 Postgres Test Gate (unset) | `dotnet test tests/ScamGraph.IntegrationTests --no-build --filter "FullyQualifiedName~PostgresRealDbTests"` | `0` | `TEST_POSTGRES_CONNECTION` trống | `Total: 2, Skipped: 2` (báo rõ `BLOCKED`, không giả PASS) | `PASS` (gate) / `BLOCKED` (PG run) |
| M1.1 Postgres Strict Gate (`REQUIRE_POSTGRES_TESTS=true`) | `$env:REQUIRE_POSTGRES_TESTS='true'; dotnet test ... --filter "FullyQualifiedName~R04_R05"` | `1` | `TEST_POSTGRES_CONNECTION` trống | `Failed: 1` (`BLOCKED: TEST_POSTGRES_CONNECTION is required...`) | `PASS` (gate) |
| M1.1 Docker Desktop / PostgreSQL 17 Container | `docker info` | `1` | Windows (Docker Desktop `4.99.0` cài sẵn, WSL2 `Stopped`) | `//./pipe/dockerDesktopLinuxEngine` chưa chạy — cần mở Docker Desktop GUI thủ công | `BLOCKED` |
| M1.2 NuGet Vulnerability Audit (sau vá `385e314`) | `dotnet list ScamGraph.sln package --vulnerable --include-transitive` | `0` | `.NET SDK 10.0.404` | **0 vulnerable packages** trên cả 4 project (đã vá `SQLitePCLRaw.lib.e_sqlite3` `2.1.10` → `2.1.14`, `GHSA-2m69-gcr7-jv3q`) | `PASS` |
| M1.2 npm Production Audit | `npm --prefix src/scamgraph-web audit --omit=dev` | `0` | Node `v24.14.1` / npm `11.11.0` | **`found 0 vulnerabilities`** (0 rủi ro runtime) | `PASS` |
| M1.2 npm Full Audit (bao gồm devDependencies) | `npm --prefix src/scamgraph-web audit` | `1` | Node `v24.14.1` | 3 lỗ hổng **chỉ ở `devDependencies`** (`vitest@3.2.7`: `@vitest/mocker` `GHSA-82fw-gwwq-j7x9`/`GHSA-qxg6-89mg-rqv8` moderate; `tinypool` `GHSA-5gmw-xhrv-c9v3`/`GHSA-85c8-ppgw-ccpr` critical). Không chạy `--force` / không nhảy major lên `vitest@5.1.2`; 0 ảnh hưởng bundle `dist/` và runtime Docker | `PASS` (assessed, dev-only) |
| Regression Backend Build (sau `385e314`) | `dotnet build ScamGraph.sln --no-restore -m:1 -nr:false` | `0` | `.NET SDK 10.0.404` | **`0 Warning(s), 0 Error(s)`** | `PASS` |
| Regression Backend Unit Tests | `dotnet test ScamGraph.sln --no-build` (`ScamGraph.UnitTests`) | `0` | Offline xUnit | `19 passed, 0 failed, 0 skipped` | `PASS` |
| Regression Backend Integration Tests (SQLite/Mock) | `dotnet test ScamGraph.sln --no-build` (`ScamGraph.IntegrationTests`) | `0` | `SqliteFallback` + Mock/Barrier Fake AI | `9 passed, 0 failed, 2 skipped` (`PostgresRealDbTests` skip do thiếu PG thật) | `PASS_MOCK` |
| Regression Frontend Unit & Build | `npm --prefix src/scamgraph-web run test && npm --prefix src/scamgraph-web run build` | `0` | Vitest `3.2.7` + Vite `6.4.6` | `3 passed`, `0` TS errors, bundle sạch | `PASS` |
| M1.3 Live OpenAI Smoke (`--live-smoke`) | Chưa chạy | — | `AI__ApiKey` trống trong `.env` | Chờ chủ dự án điền `AI__ApiKey` vào `.env` | `BLOCKED` |

---

## 2. Ma trận Kiểm thử V5 (`V5-R01` – `V5-L02` theo `IMPLEMENT_V5.md` §13)

| ID | Nhóm | Trạng thái hiện tại | Ghi chú / Bằng chứng |
|---|---|---|---|
| `V5-R01` | Build & V4 offline regression | `PASS` (unit/web, 0 warnings) / `PASS_MOCK` (SQLite integration) | Đã chạy lại toàn bộ sau commit `385e314` (`19` unit + `9` SQLite integration + `2` PG skipped + `3` Vitest + Vite build). |
| `V5-R02` | V4 API/DTO backward compatibility | `PASS_MOCK` | Chưa thay đổi bất kỳ route/DTO V4 nào. |
| `V5-R03` | PostgreSQL clean + V4→V5 migration | `BLOCKED` | Đã viết `[PostgresFact]` + suite đầy đủ (`8614ec7`); chờ bật Docker Desktop GUI để chạy `pgvector/pgvector:pg17`. |
| `V5-R04` | Vector metadata mismatch / invalid vectors | `PASS` (unit) / `BLOCKED` (real PG) | Unit `VectorSearchParityTests` pass; phần PG thật chờ Docker Desktop. |
| `V5-P01` – `V5-P05` | M2 ScamGraph Protect | `NOT_RUN` | Chưa triển khai M2 (ưu tiên M1 xong trước). |
| `V5-D01` – `V5-D14` | M3 Emerging Scam Discovery | `NOT_RUN` | Chưa triển khai M3. |
| `V5-W01` – `V5-W02` | M4 Workspace Dashboard | `NOT_RUN` | Chưa triển khai M4. |
| `V5-I01` – `V5-I05` | M5 Optional Multimodal Image | `NOT_RUN` | Tùy chọn (`OPTIONAL`). |
| `V5-S01` – `V5-S05` | Security, Privacy & Concurrency | `NOT_RUN` | Đã xử lý `NU1903` và audit npm prod = `0`; kiểm thử PG/HTTPS chờ M1.1 & M1.5. |
| `V5-E01` – `V5-E04` | Evaluation & Live Benchmark | `BLOCKED` (`V5-E04`) / `NOT_RUN` (`V5-E01..E03`) | Chờ `AI__ApiKey` trong `.env`. |
| `V5-U01` | Mobile UX & Accessibility | `NOT_RUN` | Kiểm chứng ở M2–M6. |
| `V5-L01` – `V5-L02` | Public HTTPS External E2E | `BLOCKED` | Chờ staging/production HTTPS ở M1.5/M7. |
