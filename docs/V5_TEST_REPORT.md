# ScamGraph V5 — Test & Verification Report (`V5_TEST_REPORT.md`)

Updated: `2026-11-28T05:45:18Z` (UTC)  
Commit: `54f4a1c4a79b2a278110de2f55a9523a33d0a4e0` (`main` + uncommitted M0 docs)  
Status Vocabulary: `NOT_RUN`, `BLOCKED`, `PASS`, `PASS_MOCK`, `PASS_LIVE`, `FAIL`, `DEFERRED`

> Lưu ý trung thực: Không chỉnh sửa lịch sử kiểm thử V4 trong [`docs/TEST_REPORT.md`](./TEST_REPORT.md). Mọi bài kiểm thử bỏ qua do thiếu môi trường PostgreSQL thật hoặc `AI__ApiKey` đều được ghi rõ `BLOCKED`, tuyệt đối không tính là `PASS`.

---

## 1. M0 Baseline Verification Runs (`2026-11-28`)

| Hạng mục | Lệnh thực thi | Exit Code | Môi trường | Kết quả thực tế | Trạng thái |
|---|---|---|---|---|---|
| .NET 10 Restore & Build | `dotnet restore ScamGraph.sln && dotnet build ScamGraph.sln --no-restore -m:1 -nr:false` | `0` | Windows, `.NET SDK 10.0.404` | `0 Error(s), 4 Warning(s)` (`NU1903` trên `SQLitePCLRaw.lib.e_sqlite3 2.1.10`) | `PASS` |
| Backend Unit Tests | `dotnet test ScamGraph.sln --no-build --logger "console;verbosity=normal"` (`ScamGraph.UnitTests`) | `0` | Offline xUnit / Fake HTTP | `19 passed, 0 failed, 0 skipped` (`5.69s`) | `PASS` |
| Backend Integration Tests (SQLite/Mock) | `ScamGraph.IntegrationTests` (9 suites: `ScamGraphAcceptanceIntegrationTests` + `QuotaPrivacyAndConcurrencyTests`) | `0` | `SqliteFallback` + Mock/Fake Barrier AI | `9 passed, 0 failed` (`7.88s` tổng suite) | `PASS_MOCK` |
| Backend Real PostgreSQL Tests | `PostgresRealDbTests.R04_R05_Postgres_Migration_Constraints_And_Exact_Pgvector_Cosine_Parity` | `0` (no-op) | `TEST_POSTGRES_CONNECTION` chưa đặt | Thoát sớm do chưa có PostgreSQL thật — **không tính là PASS** | `BLOCKED` |
| Frontend Install & Unit Tests | `npm --prefix src/scamgraph-web ci && npm --prefix src/scamgraph-web run test` | `0` | Node `v24.14.1`, Vitest `3.2.7` | `3 passed, 0 failed` (`StatusBadges.test.tsx`); `npm audit` báo 3 vulnerabilities (1 moderate, 2 critical) | `PASS` |
| Frontend Production Build | `npm --prefix src/scamgraph-web run build` | `0` | `tsc -b && vite build` (`Vite 6.4.6`) | `0` TS errors; build sạch `dist/` (`11.53s`) | `PASS` |
| Docker Compose Config | `docker compose config -q` | `0` | Local Docker Compose CLI | Cú pháp hợp lệ | `PASS` |
| Docker Engine / PostgreSQL Container | `docker info` | `1` | Windows (Docker Desktop chưa cài/chạy) | `open //./pipe/dockerDesktopLinuxEngine: The system cannot find the file specified` | `BLOCKED` |
| Live OpenAI Smoke (`--live-smoke`) | Chưa chạy | — | `AI__ApiKey` trống trong `.env` | Chờ chủ dự án cấp `AI__ApiKey` | `BLOCKED` |

---

## 2. Ma trận Kiểm thử V5 (`V5-R01` – `V5-L02` theo `IMPLEMENT_V5.md` §13)

| ID | Nhóm | Trạng thái hiện tại | Ghi chú / Bằng chứng |
|---|---|---|---|
| `V5-R01` | Build & V4 offline regression | `PASS` (unit/web) / `PASS_MOCK` (SQLite integration) | Đã chạy sạch sau khi cài `.NET 10.0.404` (`19` unit + `9` SQLite integration + `3` Vitest + Vite build). |
| `V5-R02` | V4 API/DTO backward compatibility | `PASS_MOCK` | Chưa có thay đổi mã nguồn V4 ở M0; tái kiểm định sau mỗi milestone. |
| `V5-R03` | PostgreSQL clean + V4→V5 migration | `BLOCKED` | Chờ PostgreSQL 17 + `pgvector` thật (`TEST_POSTGRES_CONNECTION`). |
| `V5-R04` | Vector metadata mismatch / invalid vectors | `PASS` (unit) / `BLOCKED` (real PG) | Unit `VectorSearchParityTests` pass; phần PG thật chờ `M1`. |
| `V5-P01` – `V5-P05` | M2 ScamGraph Protect | `NOT_RUN` | Chưa triển khai M2. |
| `V5-D01` – `V5-D14` | M3 Emerging Scam Discovery | `NOT_RUN` | Chưa triển khai M3. |
| `V5-W01` – `V5-W02` | M4 Workspace Dashboard | `NOT_RUN` | Chưa triển khai M4. |
| `V5-I01` – `V5-I05` | M5 Optional Multimodal Image | `NOT_RUN` | Tùy chọn (`OPTIONAL`); chỉ chạy nếu bật M5. |
| `V5-S01` – `V5-S05` | Security, Privacy & Concurrency | `NOT_RUN` | Đánh giá xuyên suốt M1–M6 (`V5-S03`/`V5-S05` cần PG thật & HTTPS). |
| `V5-E01` – `V5-E04` | Evaluation & Live Benchmark | `BLOCKED` (`V5-E04`) / `NOT_RUN` (`V5-E01..E03`) | Chờ `AI__ApiKey` cho live `A/B/C/D_NO_CARDS/D`. |
| `V5-U01` | Mobile UX & Accessibility | `NOT_RUN` | Kiểm chứng ở M2–M6. |
| `V5-L01` – `V5-L02` | Public HTTPS External E2E | `BLOCKED` | Chờ staging/production HTTPS ở M1/M7. |
