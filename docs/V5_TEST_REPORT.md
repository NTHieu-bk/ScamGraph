# ScamGraph V5 — Test & Verification Report (`V5_TEST_REPORT.md`)

Updated: `2026-11-28T10:09:00Z` (UTC)  
Branch: `upgrade/scamgraph-v5` (commit `eec09ec`+)  
Status Vocabulary: `NOT_RUN`, `BLOCKED`, `PASS`, `PASS_MOCK`, `PASS_LIVE`, `FAIL`, `DEFERRED`

> Lưu ý trung thực: Không chỉnh sửa lịch sử kiểm thử V4 trong [`docs/TEST_REPORT.md`](./TEST_REPORT.md). Chi tiết đối chứng đầy đủ nằm tại [`docs/V5_BENCHMARK_REPORT.md`](./V5_BENCHMARK_REPORT.md).

---

## 1. Kết quả Kiểm thử M1.0 – M1.4 & Task 6 (`2026-11-28`)

| Hạng mục | Lệnh thực thi | Exit Code | Môi trường | Kết quả thực tế | Trạng thái |
|---|---|---|---|---|---|
| M1.0 Git Checkpoint | `git switch -c upgrade/scamgraph-v5` | `0` | Git local | Nhánh sạch từ `7e708a5`, `.env` ignored, `REAL_SECRET_IN_HISTORY=False` | `PASS` |
| M1.1 + Task 6 Full Regression (Real PG 17 + `pgvector`) | `REQUIRE_POSTGRES_TESTS=true` + `TEST_POSTGRES_CONNECTION` `dotnet test ScamGraph.sln --no-build` | `0` | `.NET 10.0.404`, Docker `29.9.3`, `PostgreSQL 17.12`, `vector=0.8.7` | **`21/21` unit + `12/12` integration (`0` failed, `0` skipped)**; bao gồm cả 3 suite PostgreSQL thật (`R04_R05`, `M1_1`, `M1_4` V1→V2 supersede/RAG/race matrix), narrow SQLite error codes (`2067`/`1555`), metric accounting & Gemini adapter contract tests | `PASS` |
| M1.2 Dependency Security Audit | `dotnet list ... --vulnerable --include-transitive` + `npm audit --omit=dev` | `0` | `.NET 10.0.404` / Node `v24.14.1` | NuGet: **0 vulnerable** (`385e314`, `0 Warning(s)`); npm prod: **0 vulnerable**; npm dev: 3 dev-only advisories (`vitest@3.2.7`) đã đánh giá | `PASS` |
| M1.3 Live Smoke + Full E2E + Gemini Failure | `--live-smoke` + 10-step Docker live E2E + Gemini `404` live check | `0` | Docker live stack (`127.0.0.1:8088`, PG `17.12`, Gemini `gemini-3.5-flash-lite` + `gemini-embedding-001`) | `live-smoke-20261128-063814.json` (5/5 ops), 10/10 E2E steps, hard neg `no_clear_indicators`, insufficient info `insufficient_information`, live Gemini `404` → `AI_UPSTREAM_404` (`503`) | `PASS_LIVE` |
| M1.4 Validation `V2` (`ALL`) | `--dataset v2 --baseline ALL --split validation --ai-mode live` | `0` | Live Gemini Free Tier (`$0.00`) | `0` errors (`5` retries); `A` F1=`N/A`; `B/C/D_NO_CARDS/D` DecF1=`1.0000`, DecFPR=`0.0000`; `D` PatR@5=`1.0000` (`run-20261128-065500-v2-all-validation-live`) | `PASS_LIVE` |
| M1.4 Validation `V1` (`ALL`) | `--dataset v1 --baseline ALL --split validation --ai-mode live` (+ `--resume-dir`) | `0` | Live Gemini Free Tier (`$0.00`) | `0` errors; `A` DecF1=`0.8500`, FPR=`0.7500`; `B/C/D_NO_CARDS/D` DecF1=`1.0000`, DecFPR=`0.0000`, PatR@5=`1.0000`, Quote=`1.0000` (`run-20261128-065859-v1-all-validation-live`) | `PASS_LIVE` |
| M1.4 Held-Out Test `V2` (`ALL`, `--frozen-config`) | `--dataset v2 --baseline ALL --split test --ai-mode live --frozen-config ...` | `0` | Live Gemini Free Tier (`$0.00`) | `0` errors, **`0` retries**; `A` DecF1=`0.2500`, FPR=`0.2500`; `B/C/D_NO_CARDS/D` DecF1=`1.0000`, DecFPR=`0.0000`; `D` PatR@5=`1.0000` (`run-20261128-092634-v2-all-test-live`) | `PASS_LIVE` |
| M1.4 Held-Out Test `V1` (`ALL`, `--frozen-config`) | `--dataset v1 --baseline ALL --split test --ai-mode live --frozen-config ...` | `0` | Live Gemini Free Tier (`$0.00`) | `0` errors, **`0` retries**; `A` DecF1=`0.8387`, FPR=`0.5000`; `B` `1.0000`; `C` `1.0000` (PatR@5=`0.9667`); `D_NO_CARDS` DecF1=`1.0000`/PessF1=`0.9831`; `D` DecF1=`0.9836`/PessF1=`0.9836`/FPR=`0.0833`/PatR@5=`1.0000`/Quote=`1.0000` (`run-20261128-093502-v1-all-test-live`) | `PASS_LIVE` |

---

## 2. Ma trận Kiểm thử V5 (`V5-R01` – `V5-L02` theo `IMPLEMENT_V5.md` §13)

| ID | Nhóm | Trạng thái hiện tại | Ghi chú / Bằng chứng |
|---|---|---|---|
| `V5-R01` | Build & V4 regression | `PASS` (`0` warnings) | `21/21` unit + `12/12` integration (`0` skipped) + `3/3` Vitest + Vite build + Docker build. |
| `V5-R02` | V4 API/DTO backward compatibility | `PASS` | Bảo toàn tương thích ngược 100%. |
| `V5-R03` | Real PostgreSQL migration, V1→V2 supersede & race matrix | `PASS` | `R04_R05`, `M1_1`, `M1_4` trên PostgreSQL `17.12` + `pgvector 0.8.7`. |
| `V5-R04` | Vector exact search parity & invalid vector guards | `PASS` | `pgvector 0.8.7` `<=>` sai số `< 1e-5`. |
| `V5-S03` | Global quota persisted across restart/reset on real PG | `PASS` | Xác minh trực tiếp trên `M1_1`. |
| `V5-E01` – `V5-E04` | Frozen config enforcement, paired ablation & live `A/B/C/D_NO_CARDS/D` | **`PASS_LIVE`** | Hoàn tất 4 lượt chạy chính thức (`V2/V1` val & test) với `--frozen-config`, báo cáo tại [`docs/V5_BENCHMARK_REPORT.md`](./V5_BENCHMARK_REPORT.md). |
| `V5-P01` – `V5-P05` | M2 ScamGraph Protect | `NOT_RUN` | Chưa triển khai. |
| `V5-D01` – `V5-D14` | M3 Emerging Scam Discovery | `NOT_RUN` | Chưa triển khai. |
| `V5-W01` – `V5-W02` | M4 Workspace Dashboard | `NOT_RUN` | Chưa triển khai. |
| `V5-I01` – `V5-I05` | M5 Optional Multimodal Image | `NOT_RUN` | Tùy chọn (`OPTIONAL`). |
| `V5-L01` – `V5-L02` | Public HTTPS External E2E | `BLOCKED` | Chờ M1.5 staging HTTPS. |
