# ScamGraph V5 — Test & Verification Report (`V5_TEST_REPORT.md`)

Updated: `2026-11-28T06:46:30Z` (UTC)  
Branch: `upgrade/scamgraph-v5` (base `main` `7e708a5`)  
Status Vocabulary: `NOT_RUN`, `BLOCKED`, `PASS`, `PASS_MOCK`, `PASS_LIVE`, `FAIL`, `DEFERRED`

> Lưu ý trung thực: Không chỉnh sửa lịch sử kiểm thử V4 trong [`docs/TEST_REPORT.md`](./TEST_REPORT.md). Mọi kết quả live bên dưới được thực thi trên **Google AI Studio (Gemini Free Tier: `gemini-3.5-flash-lite` + `gemini-embedding-001` 1536-dim)** và **PostgreSQL `17.12` + `pgvector 0.8.7`**.

---

## 1. Kết quả Kiểm thử M1.0 – M1.4 Pilot (`2026-11-28`)

| Hạng mục | Lệnh thực thi | Exit Code | Môi trường | Kết quả thực tế | Trạng thái |
|---|---|---|---|---|---|
| M1.0 Git Checkpoint | `git switch -c upgrade/scamgraph-v5` | `0` | Git local | Nhánh sạch từ `7e708a5`, `.env` ignored, `REAL_SK_IN_HISTORY=False` | `PASS` |
| M1.1 Real PostgreSQL 17 + `pgvector` Suite | `REQUIRE_POSTGRES_TESTS=true` + `TEST_POSTGRES_CONNECTION` `dotnet test ScamGraph.sln --no-build` | `0` | Docker `29.9.3`, `PostgreSQL 17.12`, `vector=0.8.7` | **`19/19` unit + `11/11` integration (`0` skipped)**; đã vá 2 lỗi đồng thời/thứ tự `Superseded` (`2b2ebcd`) | `PASS` (PG) / `PASS_MOCK` (AI trong integration) |
| M1.2 Dependency Security Audit | `dotnet list ... --vulnerable --include-transitive` + `npm audit --omit=dev` | `0` | `.NET 10.0.404` / Node `v24.14.1` | NuGet: **0 vulnerable** (`385e314`, `0 Warning(s)`); npm prod: **0 vulnerable**; npm dev: 3 dev-only advisories trên `vitest@3.2.7` đã đánh giá | `PASS` |
| M1.3 `--live-smoke` | `dotnet run --project evaluation/runner --no-build -- --live-smoke` | `0` | Live Gemini (`gemini-3.5-flash-lite` + `gemini-embedding-001` 1536-dim) | **5/5 live operations PASS** (`extract`, `report_embed`, `pattern_draft`, `approval_embed`, `rag_assess`); artifact: `evaluation/results/live-smoke-20261128-063814.json` | `PASS_LIVE` |
| M1.3 Full Live E2E Workflow (Docker Stack) | 10 bước E2E trên `http://127.0.0.1:8088` (`scamgraph-api` + `scamgraph-postgres`) | `0` | Docker live stack (`AI__Mode=live`, PostgreSQL `17.12`, Gemini) | `R1/R2` analyzed → `similar=0.725` → `evidence` accepted → `PAT-001 v1` drafted & approved → `R3` unseen variant matched `PAT-001:v1(sim=0.82)` → `revoked` → `R4` `no_match` (`0` cites) & `R3` historical status `revoked` → `R5` hard neg `no_clear_indicators` → `R6` `insufficient_information` | `PASS_LIVE` |
| M1.3 Provider Failure Handling | `POST /api/v1/reports/{id}/analyze` khi upstream trả `HTTP 429` | `0` (verified 503) | Live Docker API | Trả `HTTP 503` (`AI_UPSTREAM_429`), lưu DB `status="failed"`, `assessment=null`, không fallback mock | `PASS_LIVE` |
| M1.4 Pilot Diagnostic (`gemini-4-hydrogen`) | `--dataset v2 --baseline D --split validation --ai-mode live` | `0` | Live Gemini (`gemini-4-hydrogen`) | `ErrorRate=0.8750/1.0000` (`AI_UPSTREAM_503`/`429`) — không dùng cho bulk eval (`run-20261128-064202-v2-d-validation-live`) | `FAIL` (model quota) |
| M1.4 Validation Pilot (`gemini-3.5-flash-lite`) | `--dataset v2 --baseline D --split validation --ai-mode live` | `0` | Live Gemini (`gemini-3.5-flash-lite` + `gemini-embedding-001`, \$0.00) | **`ErrorRate=0.0000`**, `Coverage=0.8750` (7/8 decided, 1/8 abstained), `DecidedF1=1.0000`, `DecidedFPR=0.0000`, `PatternRecall@5=1.0000` (`D`), `QuoteExistence=1.0000`, Med `4128/4391 ms` (`run-20261128-064452-v2-d-validation-live`) | `PASS_LIVE` |
| M1.4 Full Benchmark (`v1` & `v2`, `ALL`) | Chưa chạy full | — | Chờ owner duyệt kế hoạch & model lock | Chờ phê duyệt sau báo cáo pilot | `NOT_RUN` |

---

## 2. Ma trận Kiểm thử V5 (`V5-R01` – `V5-L02` theo `IMPLEMENT_V5.md` §13)

| ID | Nhóm | Trạng thái hiện tại | Ghi chú / Bằng chứng |
|---|---|---|---|
| `V5-R01` | Build & V4 regression | `PASS` (`0` warnings) | `19/19` unit + `11/11` integration (`0` skipped) + `3/3` Vitest + Vite build + Docker build. |
| `V5-R02` | V4 API/DTO backward compatibility | `PASS` | Toàn bộ API V4 tương thích ngược. |
| `V5-R03` | Real PostgreSQL clean migration & lifecycle | `PASS` | `R04_R05` + `M1_1` + container `scamgraph-api` trên PostgreSQL `17.12` + `pgvector 0.8.7`. |
| `V5-R04` | Vector exact search parity & invalid vector guards | `PASS` | `pgvector 0.8.7` `<=>` khớp `ComputeCosineSimilarity` sai số `< 1e-5`. |
| `V5-S03` | Global quota persisted across restart/reset on real PG | `PASS` | Kiểm chứng trên `M1_1_RealPostgres_Full_Workflow_...`. |
| `V5-E04` | Live arbitrary input + live pilot | `PASS_LIVE` (E2E + pilot) / `NOT_RUN` (full `A/B/C/D`) | `live-smoke-20261128-063814.json`, `run-20261128-064452-v2-d-validation-live`. |
| `V5-P01` – `V5-P05` | M2 ScamGraph Protect | `NOT_RUN` | Chờ xong M1. |
| `V5-D01` – `V5-D14` | M3 Emerging Scam Discovery | `NOT_RUN` | Chưa triển khai. |
| `V5-W01` – `V5-W02` | M4 Workspace Dashboard | `NOT_RUN` | Chưa triển khai. |
| `V5-I01` – `V5-I05` | M5 Optional Multimodal Image | `NOT_RUN` | Tùy chọn (`OPTIONAL`). |
| `V5-L01` – `V5-L02` | Public HTTPS External E2E | `BLOCKED` | Chờ M1.5 staging HTTPS. |
