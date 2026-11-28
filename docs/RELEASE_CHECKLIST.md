# Release & Submission Checklist (`RELEASE_CHECKLIST.md`)

Updated: `2026-11-27T17:40:00Z`

> **Release Readiness Verdict:** **`BLOCKED` (Not Yet Release-Ready)**.
> Per `AUDIT_AND_FIX.md` §13 & §14, offline P0 code/security/concurrency/metric fixes (`R0`, offline `R2`) pass, while live provider, real PostgreSQL container, live benchmark, and public HTTPS deployment gates (`R1`, `R3`, `R4`, `R5`) remain `BLOCKED` pending project-owner credentials, Docker daemon startup, and approved hosting.

---

## 1. Release Gates (`R0` – `R5`)

| Gate | Scope | Status | Blocker / Notes |
|---|---|---|---|
| `R0` | `FIX-00` Contract & Baseline | `PASS` | Full 386-line `IMPLEMENT.md` verified (`SHA-256: 709EC481...`); Git baseline `bdbb657` recorded. |
| `R1` | `FIX-01`, `FIX-02` Live AI + PostgreSQL | `BLOCKED` | `R02` fake-HTTP contracts & `InitialPostgresSchema` migration `PASS`; blocked on missing `AI__ApiKey` and inactive Docker Linux Engine (`//./pipe/dockerDesktopLinuxEngine`). |
| `R2` | `FIX-03`, `FIX-05`, `FIX-06` Metrics, Quota, Concurrency | `PASS_MOCK` | `R06`–`R16` pass on offline/SQLite + barrier harness; must re-run `R09`–`R13` against real PostgreSQL once `R1` unblocks. |
| `R3` | `FIX-04` Live E2E + Live Benchmark/Ablation | `BLOCKED` | Requires `AI__ApiKey` + PostgreSQL to execute `--baseline ALL --split validation` then frozen `--split test`. |
| `R4` | `FIX-07`, `FIX-08` Docker Build + Public HTTPS URL | `BLOCKED` | `.dockerignore`, `docker compose config -q`, and UX fixes `PASS`/`PASS_MOCK`; Docker build & cloud HTTPS deploy blocked on daemon + hosting approval. |
| `R5` | `FIX-09` Final Release Candidate Sign-off | `BLOCKED` | Cannot sign off Release Candidate while `R1`/`R3`/`R4` are `BLOCKED`. |

---

## 2. Contest Submission Deliverables Checklist

| Deliverable | Requirement | Status | Action Required |
|---|---|---|---|
| **1. Online Usable Product (HTTPS URL)** | Reachable in incognito / external network, `AI__Mode=live`, `/api/v1/health/ready` = `200`, synthetic-only notice, no mock banner | `BLOCKED` | Start Docker / deploy to approved cloud host with `AI__ApiKey`, `Security__EntityHmacSecret` (>= 16 chars), `Demo__GlobalDailyRequestLimit`, and TLS; run external Playwright smoke. |
| **2. Source Code `.zip`** | Clean repository source, `README.md`, `IMPLEMENT.md`, migrations, tests, eval manifests, third-party/AI disclosures; **exclude** `.env`, `bin/`, `obj/`, `node_modules/`, `dist/`, `.git/` | `NOT_RUN` | Package via `git archive -o ScamGraph-V4-Source.zip HEAD` after live smoke & final commit freeze; verify clean unzip + build. |
| **3. Usage Guide PDF (`<= 1 A4 page`)** | Public HTTPS URL, demo instructions, synthetic-only warning, role switch/reset guide, 3 quick test scenarios | `NOT_RUN` | Author 1-page PDF after final public HTTPS URL is live and verified. |
| **4. Presentation Deck PDF (`<= 10 slides`)** | Problem, Persona, AS-IS vs TO-BE, V4 Product Flow, AI Architecture, Similarity vs Evidence Separation, Pattern Card RAG, **actual** evaluation & limitations, Roadmap, Team | `NOT_RUN` | Populate Slide 8 strictly from actual live `evaluation/results/<live-run-id>/metrics.json` after `R3` completes; zero invented KPIs. |
| **5. Product Demo Video MP4 (`<= 3 minutes`)** | Screen recording of real running product (`~2:45` target) following `docs/DEMO.md` (fresh report -> evidence review -> approve card -> unseen variant warning -> hard negative -> revoke/reset); no secrets visible | `NOT_RUN` | Record against live `AI__Mode=live` deployment once `R1`/`R4` are unblocked. |
| **6. Contest Rules & Eligibility Verification** | Verify official deadline, team size, age/student/professional eligibility, and asset rules on `https://techday.momo.vn/` | `NOT_RUN` | Project owner & team members must confirm directly with organizer. |

---

## 3. Exact Unblocking Sequence for Project Owner

1. **Start Docker Desktop (Linux/WSL2 Engine)** on workstation and run:
   ```powershell
   docker compose up -d postgres
   $env:TEST_POSTGRES_CONNECTION = "Host=localhost;Port=5432;Database=scamgraph;Username=app;Password=scamgraph_local_dev_only"
   dotnet test ScamGraph.sln
   docker build -t scamgraph:local-audit .
   ```
2. **Configure Permitted OpenAI API Key** (in local shell or untracked `.env` — never commit):
   ```powershell
   $env:AI__ApiKey = "<YOUR_PERMITTED_OPENAI_KEY>"
   $env:AI__ChatModel = "gpt-4o-mini"
   $env:AI__EmbeddingModel = "text-embedding-3-small"
   dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --live-smoke
   ```
3. **Run Validation Split, Freeze Threshold, Then Run Held-Out Test Benchmark (`R3`)**:
   ```powershell
   dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --dataset v1 --baseline ALL --split validation
   dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --dataset v1 --baseline ALL --split test
   dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --dataset v2 --baseline ALL --split test
   ```
4. **Deploy to Approved HTTPS Host (`R4`)**, verify `/api/v1/health/ready` returns `200`, run Playwright against the live HTTPS URL, and produce the 1-page PDF, 10-slide PDF, 3-minute MP4, and `git archive` source ZIP (`R5`).
