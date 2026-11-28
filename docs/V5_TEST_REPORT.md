# ScamGraph V5 — Test & Verification Report (`V5_TEST_REPORT.md`)

Updated: `2026-11-28T06:21:00Z` (UTC)  
Commit: `2b2ebcd`+ (branch `upgrade/scamgraph-v5`, branched from `main` `7e708a5`)  
Status Vocabulary: `NOT_RUN`, `BLOCKED`, `PASS`, `PASS_MOCK`, `PASS_LIVE`, `FAIL`, `DEFERRED`

> Lưu ý trung thực: Không chỉnh sửa lịch sử kiểm thử V4 trong [`docs/TEST_REPORT.md`](./TEST_REPORT.md). Mọi hạng mục bị chặn bởi tài khoản OpenAI hết credit (`credit_balance_exhausted`) đều ghi rõ `BLOCKED`, không dùng mock để giả lập kết quả live.

---

## 1. Kết quả Kiểm thử M1.0 – M1.4 (`2026-11-28`)

| Hạng mục | Lệnh thực thi | Exit Code | Môi trường | Kết quả thực tế | Trạng thái |
|---|---|---|---|---|---|
| M1.0 Git Checkpoint | `git switch -c upgrade/scamgraph-v5` + `git show --stat 7e708a5` | `0` | Git local | Nhánh sạch từ `7e708a5`, `.env` ignored, `HISTORY_HAS_SK=False` | `PASS` |
| M1.1 Docker Engine & Postgres 17 | `docker version` + `docker compose up -d postgres` + `psql` | `0` | Docker `29.9.3` Linux, `pgvector/pgvector:pg17` | `PostgreSQL 17.12`, `vector=0.8.7`, container `(healthy)`, port `127.0.0.1:5432->5432/tcp` | `PASS` |
| M1.1 Real PostgreSQL Integration Suite (`R04_R05` + `M1_1`) | `REQUIRE_POSTGRES_TESTS=true` + `TEST_POSTGRES_CONNECTION` `dotnet test ScamGraph.sln --no-build` | `0` | Real PostgreSQL `17.12` + `pgvector 0.8.7` (disposable per-test DBs) | **`11 passed, 0 failed, 0 skipped`** (2/2 real PG tests executed; đã phát hiện & vá 2 lỗi đồng thời/thứ tự `Superseded` trong `2b2ebcd`) | `PASS` (real PG) / `PASS_MOCK` (AI layer trong integration) |
| M1.1 Backend Unit Tests | `dotnet test ScamGraph.sln --no-build` (`ScamGraph.UnitTests`) | `0` | `.NET 10.0.404` Offline xUnit | **`19 passed, 0 failed, 0 skipped`** | `PASS` |
| M1.1 Backend Build | `dotnet build ScamGraph.sln --no-restore -m:1 -nr:false` | `0` | `.NET 10.0.404` | **`0 Warning(s), 0 Error(s)`** | `PASS` |
| M1.2 Dependency Security Audit | `dotnet list ... --vulnerable --include-transitive` + `npm audit --omit=dev` + `npm audit` | `0` / `0` / `1` | `.NET 10.0.404` / Node `v24.14.1` | NuGet: **0 vulnerable** (sau vá `SQLitePCLRaw.lib.e_sqlite3 2.1.14`, `385e314`); npm prod: **0 vulnerable**; npm dev: 3 dev-only advisories trên `vitest@3.2.7` đã đánh giá | `PASS` |
| M1.3 Docker Full Stack Build & Health (`AI__Mode=live`) | `docker compose up --build -d` (`API_PORT=8088`) + `/health/live` + `/health/ready` + `/` | `0` | Docker `scamgraph-api` + `scamgraph-postgres` | Migration `InitialPostgresSchema` chạy thành công; `/health/live`=`200`, `/health/ready`=`200` (`ready`), SPA `/`=`200`, `session.aiMode="live"` | `PASS` |
| M1.3 Live Provider Failure Handling | `POST /api/v1/reports/{id}/analyze` trên container Docker live | `0` (verified 503) | Live Docker API + OpenAI `429 credit_balance_exhausted` | Trả `HTTP 503` (`AI_UPSTREAM_429`), lưu DB `status="failed"`, `assessment=null`, **không fallback mock** và không trả nhãn an toàn giả | `PASS_LIVE` (failure path) |
| M1.3 `--live-smoke` & Live E2E Workflow | `dotnet run --project evaluation/runner -- --live-smoke` | `1` | Live OpenAI (`AI__Mode=live`) | OpenAI trả `HTTP 429` (`insufficient_quota` / `credit_balance_exhausted`) — tài khoản hết credit | `BLOCKED` |
| M1.4 Validation Pilot (`v2 validation`) & Full Benchmark | Chưa chạy pilot | — | Live OpenAI | Đã tính xong số request & ước tính chi phí (~`\$0.021` pilot, ~`\$0.23` full); bị chặn cùng lỗi `credit_balance_exhausted` | `BLOCKED` |

---

## 2. Ma trận Kiểm thử V5 (`V5-R01` – `V5-L02` theo `IMPLEMENT_V5.md` §13)

| ID | Nhóm | Trạng thái hiện tại | Ghi chú / Bằng chứng |
|---|---|---|---|
| `V5-R01` | Build & V4 regression | `PASS` (unit/web/PG, `0` warnings) | `19/19` unit + `11/11` integration (`0` skipped) + `3/3` Vitest + Vite build + Docker image build. |
| `V5-R02` | V4 API/DTO backward compatibility | `PASS` | Không thay đổi phá vỡ contract V4; fix `2b2ebcd` bảo toàn đúng mã lỗi `409 CONCURRENT_VERSION_STATE_CHANGE`. |
| `V5-R03` | Real PostgreSQL clean migration & lifecycle | `PASS` | `R04_R05` + `M1_1` + container `scamgraph-api` áp dụng `InitialPostgresSchema` trên PostgreSQL `17.12` + `pgvector 0.8.7`. |
| `V5-R04` | Vector exact search parity & invalid vector guards | `PASS` | Xác minh toán tử `<=>` của `pgvector 0.8.7` khớp `ComputeCosineSimilarity` sai số `< 1e-5`. |
| `V5-S03` | Global quota persisted across restart/reset on real PG | `PASS` | Đã kiểm chứng trực tiếp trên `M1_1_RealPostgres_Full_Workflow_...` (PostgreSQL `global_quota_counters` chặn `429` sau restart & reset). |
| `V5-P01` – `V5-P05` | M2 ScamGraph Protect | `NOT_RUN` | Chưa triển khai M2 (chờ xong M1). |
| `V5-D01` – `V5-D14` | M3 Emerging Scam Discovery | `NOT_RUN` | Chưa triển khai M3. |
| `V5-W01` – `V5-W02` | M4 Workspace Dashboard | `NOT_RUN` | Chưa triển khai M4. |
| `V5-I01` – `V5-I05` | M5 Optional Multimodal Image | `NOT_RUN` | Tùy chọn (`OPTIONAL`). |
| `V5-E01` – `V5-E04` | Evaluation & Live Benchmark | `BLOCKED` (`V5-E04`) / `NOT_RUN` (`V5-E01..E03`) | Chặn bởi OpenAI `credit_balance_exhausted`. |
| `V5-U01` | Mobile UX & Accessibility | `NOT_RUN` | Kiểm chứng ở M2–M6. |
| `V5-L01` – `V5-L02` | Public HTTPS External E2E | `BLOCKED` | Chờ M1.5 staging HTTPS. |
