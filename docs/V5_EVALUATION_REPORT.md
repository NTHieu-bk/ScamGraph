# ScamGraph V5 — Prevention ALL-Baseline & Stability Evaluation Report (M6 Stage 2)

> **Status:**
> - **Prevention Validation `ALL` (`20` samples × `5` baselines `A, B, C, D_NO_CARDS, D` + Integrated 5-Sample Pilot + Support Cache):** **100% COMPLETE** (`status: completed`).
> - **Prevention Held-Out Test `ALL` (`40` samples):** **PARTIAL / CHECKPOINTED AT ~85%** (`status: incomplete_quota_exhausted` — `A` `40/40`, `B` `40/40`, `C` `40/40`, `D_NO_CARDS` `34/40`, `D` `0/40`). Stopped cleanly on **3 consecutive `HTTP 429` rejections from Chat gateway `1gw.gwai.cloud`** (`QUOTA_STOP`); Owner approved closing Stage 2 without additional paid Chat API calls.
> - **Stability (`12` samples × Run 2 & Run 3):** **`NOT_RUN`** (blocked by the same `1gw.gwai.cloud` `HTTP 429` quota limit; checkpoint-ready to execute if quota is restored later).
> - **Discovery V5 (`36` Validation + `60` Held-Out Test):** **100% COMPLETE** — see [V5_DISCOVERY_EVALUATION_REPORT.md](V5_DISCOVERY_EVALUATION_REPORT.md).
> - **Frozen V4 Baseline:** Untouched (`IMPLEMENT.md`, `evaluation/results/*`, V4 datasets/manifests unchanged).

---

## 1. Executive Summary

We evaluated ScamGraph V5 Prevention across all five baselines (`A`, `B`, `C`, `D_NO_CARDS`, `D`) on `prevention_v5.jsonl` (`72` synthetic Vietnamese samples: `12` support + `20` validation + `40` held-out test) with `6` approved support Pattern Cards (`support_pattern_cards_v5.json`) derived strictly from the support split.

### Headline Results
1. **Every LLM baseline (`B`, `C`, `D_NO_CARDS`, `D`) dramatically outperforms the non-AI rule baseline (`A`) with `0.0000` False Positive Rate across all completed runs:**
   - **Validation (`20` samples, 100% complete):**
     - `A` (Rule-only): `Decided F1 = N/A` (`TP=0, FP=1, TN=6, FN=11`), `FPR = 0.1429`.
     - `B` (LLM-only): `Decided F1 = 1.0000`, `Pessimistic F1 = 0.9524`, `FPR = 0.0000`, `Errors = 0`.
     - `C` (LLM + Raw Similar Reports): `Decided F1 = 1.0000`, `Pessimistic F1 = 0.9524`, `FPR = 0.0000`, `PatternRecall@5 = 1.0000`, `Errors = 1` (`AI_UPSTREAM_408`).
     - `D_NO_CARDS` (Full Pipeline without Pattern Cards): `Decided F1 = 1.0000`, `Pessimistic F1 = 0.9000`, `FPR = 0.0000`, `Errors = 1` (`InvalidOperationException`).
     - `D` (Full Pipeline + Approved Pattern Cards): `Decided F1 = 1.0000`, `Pessimistic F1 = 0.9000`, `FPR = 0.0000`, `PatternRecall@5 = 0.7500` (`Conditional PatternRecall@5 = 1.0000`), `QuoteExistence = 0.9796 (96/98)`, `Errors = 1` (`InvalidOperationException`).
   - **Held-Out Test (`40` samples, checkpointed before `D` due to gateway `HTTP 429`):**
     - `A` (`40/40`): `Decided F1 = 0.2308` (`TP=3, FP=3, TN=14, FN=17`), `FPR = 0.1765`.
     - `B` (`40/40`): `Decided F1 = 1.0000` (`TP=18, FP=0, TN=16, FN=0`), `Pessimistic F1 = 0.9474`, `FPR = 0.0000`, `QuoteExistence = 1.0000 (155/155)`, `Errors = 2`.
     - `C` (`40/40`): `Decided F1 = 1.0000` (`TP=18, FP=0, TN=15, FN=0`), `Pessimistic F1 = 0.9474`, `FPR = 0.0000`, `PatternRecall@5 = 0.8571 (12/14)` (`Conditional = 1.0000`), `QuoteExistence = 1.0000 (169/169)`, `Errors = 3`.
     - `D_NO_CARDS` (`34/40` prefix): `Decided F1 = 1.0000` (`TP=16, FP=0, TN=13, FN=0`), `Pessimistic F1 = 0.8889` *(on 34-sample prefix)*, `FPR = 0.0000`, `QuoteExistence = 1.0000 (134/134)`, `Errors = 4`.
     - `D` (`0/40`): `INCOMPLETE_QUOTA_EXHAUSTED` (stopped cleanly on gateway `HTTP 429`).
2. **Scientific Honesty on `D` vs `B / C / D_NO_CARDS`:**
   - On Validation, **`D` does NOT outperform `B` or `D_NO_CARDS` on binary classification F1** (`riskChangedCount = 0` between paired `D_NO_CARDS` and `D`; `B` had `0` errors while `D` had `1` extraction parser error).
   - The measured value of `D` is **structured Pattern Card grounding & retrieval** (`Conditional PatternRecall@5 = 1.0000` on Validation; `QuoteExistence = 0.9796`), at the cost of higher prompt tokens (`456,852` vs `140,178` for `D_NO_CARDS`) and median latency (`30,680 ms` vs `27,469 ms`).
   - Because Held-Out Test `D` was blocked by `HTTP 429` before starting, **no held-out claim is made for `D` vs `D_NO_CARDS`**.
3. **Reliability Root Cause Identified (`InvalidOperationException` on ~5–10% of Extractions):**
   - Across Validation + Test, `10` baseline outcomes failed with `InvalidOperationException` (plus `1` `AI_INVALID_SCHEMA` and `1` `AI_UPSTREAM_408`).
   - Root cause: `OpenAiProviderClient.ParseAndValidateExtractionPayload` calls `JsonElement.GetString()` without guarding `ValueKind == JsonValueKind.String` (e.g., if `gemini-3.8-flash` returns numeric `"schemaVersion": 1` instead of `"1"`), throwing an unretried `InvalidOperationException` instead of mapping to retryable `AI_INVALID_SCHEMA`. Additionally, HTTP `408` was not retried as a transient upstream error. Documented transparently without altering frozen benchmark code mid-run.

---

## 2. Dataset, Support Cache & Frozen Configuration Provenance

| Field | Value |
|---|---|
| Dataset file | `evaluation/data/prevention_v5.jsonl` (`72` samples: `12` support + `20` validation + `40` test) |
| Dataset LF SHA-256 | `00fcc6fcbc77228a1e1b902424823a527f791754b329aac33930ca6a0ed15743` |
| Support cards file | `evaluation/data/support_pattern_cards_v5.json` (`6` approved cards from `V5-PREV-SUP-01..12`) |
| Support cards LF SHA-256 | `4584f8f03985948665436f68b028c527af1a3f13a0bb7c3f52d26beb57ecf90f` |
| Support cache file | `evaluation/results_v5/support_cache_v5.json` (provenance-verified reuse between Validation & Test) |
| Frozen config file | `evaluation/results_v5/frozen_config_v5.json` (frozen before Held-Out Test) |
| Frozen `configSha256` | `11b53a7356f1facdd1e336c794f6603d859b3644fce4082b6d42acf9a32de225` |
| Chat provider / model | `https://1gw.gwai.cloud/v1` (`AnthropicMessages`), `gemini-3.8-flash` (`modelIdentityUnverifiedViaGateway = true`), `max_tokens = 4096` |
| Embedding provider / model | `https://generativelanguage.googleapis.com/v1beta/openai`, `gemini-embedding-001` (`1536` dims), `minEmbeddingSpacingMs = 1000` |
| Manifest schema | `v5.2` (source commit `cf44620` + Stage 2A–2D EvalRunner & HTTP hardening) |

### Split Composition (`manifest_v5.json`)
- **Support (`12`):** `12` scam reports (`2` per approved Pattern Card `V5-PAT-JOB-01..V5-PAT-FAM-06`). Zero overlap in `templateFamily` or `campaignId` with Validation or Test.
- **Validation (`20`):** `8` known scam, `3` novel scam, `7` benign/hard negative, `2` ambiguous (`insufficient_information`).
- **Held-Out Test (`40`):** `14` known scam, `6` novel scam, `17` benign/hard negative, `3` ambiguous (`insufficient_information`).

---

## 3. Prevention Validation `ALL` Results (100% Complete — `n = 20`)

Artifact: `evaluation/results_v5/run-20261129-113106-v5-all-validation-live/metrics.json`  
Wall time: `2026-11-29 13:01:04Z → 13:25:13Z` (~24.1 min, including support cache build: `12` Chat + `18` Embed HTTP calls).

### 3.1 Integrated 5-Sample Validation Pilot (`V5-PREV-VAL-01..05`)
Executed inline as the first 5 samples of Validation (no separate duplicate pilot run; config unchanged so retained in Validation metrics):
- `VAL-01` (known scam) & `VAL-04` (known scam): `suspicious`, rank #1 Pattern Card hit in `D`.
- `VAL-02` (novel scam): `suspicious` across all LLM baselines (`B/C/D_NO_CARDS/D`).
- `VAL-03` (hard negative): `no_clear_indicators` on `B/D_NO_CARDS/D`, False Positive on `A`, `AI_UPSTREAM_408` error on `C`.
- `VAL-05` (ambiguous): cleanly abstained (`insufficient_information`) on `B/C/D_NO_CARDS/D`.

### 3.2 Full Validation `ALL` Metrics Table

| Baseline | Decided / Abst / Err | Coverage | TP / FP / TN / FN | Decided F1 | Decided FPR | Pessimistic F1 | PatternRecall@5 (Cond.) | Quote Existence | Med / P95 Lat (ms) | Physical HTTP Calls | Prompt / Compl. Tokens |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| **A** | `20 / 0 / 0` | `1.0000` | `0 / 1 / 6 / 11` | `N/A` | `0.1429` | `N/A` | `N/A` | `1.0000` (`1/1`) | `0 / 0` | `0` | `0 / 0` |
| **B** | `17 / 3 / 0` | `0.8500` | `10 / 0 / 7 / 0` | `1.0000` | `0.0000` | `0.9524` | `N/A` | `1.0000` (`104/104`) | `23,554 / 31,647` | `40` | `146,802 / 130,056` |
| **C** | `16 / 3 / 1` | `0.8000` | `10 / 0 / 6 / 0` | `1.0000` | `0.0000` | `0.9524` | `1.0000` (`1.0000`) | `1.0000` (`92/92`) | `28,205 / 37,353` | `60` | `265,698 / 137,793` |
| **D_NO_CARDS** | `16 / 3 / 1` | `0.8000` | `9 / 0 / 7 / 0` | `1.0000` | `0.0000` | `0.9000` | `N/A` | `1.0000` (`98/98`) | `27,469 / 34,481` | `58` | `140,178 / 130,758` |
| **D** | `16 / 3 / 1` | `0.8000` | `9 / 0 / 7 / 0` | `1.0000` | `0.0000` | `0.9000` | `0.7500` (`1.0000`) | `0.9796` (`96/98`) | `30,680 / 45,421` | `20` *(paired reuse)* | `456,852 / 166,758` |

*Notes:*
- `QuoteExistence` verifies substring grounding in the redacted source text (`quoteExistenceIsNotSemanticCorrectness = true`).
- `D` reused `D_NO_CARDS` extraction & embedding (`pairedAblationReusedExtractionAndEmbedding = true`), making `20` physical assessment HTTP calls (`58` logical total calls).
- Validation paired ablation (`paired_ablation_diff.json`): `totalCompared = 20`, **`riskChangedCount = 0`** (no risk-level flip between `D_NO_CARDS` and `D`; `2` ungrounded quotes rejected in `D` vs `0` in `D_NO_CARDS`).
- Validation errors (`3` total across `100` baseline-sample runs): `C/V5-PREV-VAL-03` (`AI_UPSTREAM_408`), `D_NO_CARDS/V5-PREV-VAL-09` (`InvalidOperationException`), `D/V5-PREV-VAL-09` (`InvalidOperationException`, propagated from paired extraction).
- Embedding token usage: `not_reported` (Google's OpenAI-compatible embedding endpoint omits `usage`; never reported as `0`).

---

## 4. Prevention Held-Out Test `ALL` Results (Partial — Checkpointed at ~85%)

Artifact: `evaluation/results_v5/run-20261129-141605-v5-all-test-live/checkpoint_outcomes.jsonl` + `run_manifest.json`  
Manifest Status: **`incomplete_quota_exhausted`** (`stopReason: "Persistent HTTP 429 (3 consecutive rate/quota rejections); stopping cleanly with checkpoint."`)  
Support Cache Reused: **`true`** (`0` setup Chat/Embed HTTP calls; verified provenance from `run-20261129-113106-v5-all-validation-live`).

*All metrics below are computed directly from the persisted `checkpoint_outcomes.jsonl` (`154` completed outcomes across `A`, `B`, `C`, and `D_NO_CARDS` prefix `TST-01..34`).*

| Baseline | Progress | Decided / Abst / Err | Coverage | TP / FP / TN / FN | Decided F1 | Decided FPR | Pessimistic F1 | PatternRecall@5 (Cond.) | Quote Existence | Med / P95 Lat (ms) | Physical HTTP Calls (Retries) | Prompt / Compl. Tokens |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| **A** | **`40/40`** | `40 / 0 / 0` | `1.0000` | `3 / 3 / 14 / 17` | `0.2308` | `0.1765` | `0.2308` | `N/A` | `1.0000` (`3/3`) | `0 / 0` | `0` (`0`) | `0 / 0` |
| **B** | **`40/40`** | `35 / 3 / 2` | `0.8750` | `18 / 0 / 16 / 0` | `1.0000` | `0.0000` | `0.9474` | `N/A` | `1.0000` (`155/155`) | `23,437 / 38,090` | `80` (`2`) | `272,322 / 256,644` |
| **C** | **`40/40`** | `34 / 3 / 3` | `0.8500` | `18 / 0 / 15 / 0` | `1.0000` | `0.0000` | `0.9474` | `0.8571` (`1.0000`) | `1.0000` (`169/169`) | `25,904 / 44,544` | `116` (`2`) | `500,970 / 265,749` |
| **D_NO_CARDS** | **`34/40`** *(partial)* | `29 / 1 / 4` | `0.8529` | `16 / 0 / 13 / 0` | `1.0000` | `0.0000` | `0.8889`* | `N/A` | `1.0000` (`134/134`) | `23,707 / 30,772` | `96` (`2`) | `216,498 / 195,150` |
| **D** | **`0/40`** *(blocked)* | `—` | `—` | `—` | `—` | `—` | `—` | `—` | `—` | `—` | `0` | `0 / 0` |

*\*`D_NO_CARDS` metrics reflect the completed `34/40` prefix (`TST-01..34`) only and are NOT directly comparable to full `40/40` `B`/`C` without completing `TST-35..40`.*

### Held-Out Test Error Breakdown (`9` total across `154` completed outcomes)
- **`B` (`2`):** `V5-PREV-TST-18` (`InvalidOperationException`), `V5-PREV-TST-36` (`InvalidOperationException`).
- **`C` (`3`):** `V5-PREV-TST-12` (`InvalidOperationException`), `V5-PREV-TST-23` (`InvalidOperationException`), `V5-PREV-TST-30` (`AI_INVALID_SCHEMA`).
- **`D_NO_CARDS` (`4`):** `V5-PREV-TST-07`, `V5-PREV-TST-10`, `V5-PREV-TST-12`, `V5-PREV-TST-23` (all `InvalidOperationException`).
- **Prior failed attempts preserved in manifest (`run_manifest.json`):** `failedRecordsCount = 9`, `failedHttpCalls = 9`, `failedRetries = 0`.
- **Blocker on Resume (`2026-11-29 16:45:51Z → 16:46:04Z`):** Resuming from `TST-35` hit **3 consecutive `HTTP 429`** responses from `https://1gw.gwai.cloud/v1/messages`. Per Owner's budget/quota stop rule, no additional credits were purchased and Stage 2 closed cleanly with the checkpoint intact.

---

## 5. Stability Evaluation & Human Semantic Review Status

### 5.1 Stability (`12` Predeclared Validation Samples × `3` Full Pipeline Runs)
- **Status:** **`NOT_RUN`** (blocked by `1gw.gwai.cloud` `HTTP 429` quota limit; requires `48` Chat + `24` Embed HTTP calls for Run 2 & Run 3 paired against Validation Run 1).
- **Predeclared 12 IDs (`manifest_v5.json`):** `V5-PREV-VAL-01, 04, 06, 02, 12, 13, 03, 14, 15, 16, 05, 20`.
- **Implementation Ready:** `evaluation/runner/StabilityEvalRunner.cs` (`--task stability`) is implemented, compiled, and unit-tested; ready to run without code changes whenever Chat gateway quota is available.

### 5.2 Semantic Evidence Review (`PENDING_HUMAN_REVIEW`)
- **Validation Paired Ablation (`D_NO_CARDS` vs `D`):** `evaluation/results_v5/run-20261129-113106-v5-all-validation-live/paired_ablation_diff.json` (`20` samples, `riskChangedCount = 0`) — **`PENDING_HUMAN_REVIEW`** (never auto-filled by LLM or scripts).
- **Held-Out Test `15` Predeclared Samples (`manifest_v5.json`):** `PENDING_COMPLETION_OF_TEST_D` (requires Held-Out Test `D` completion to generate paired `semantic_review_sheet.json`).
- **Investigation Time (`investigationTimeSeconds`):** `N/A (requires consented paired human analyst study)`.

---

## 6. Total Stage 2 Provider Accounting (All Live Runs Combined)

| Stage 2 Live Run | Status | Physical HTTP Calls | Retries | Prompt Tokens | Completion Tokens *(incl. thinking)* | Embedding Usage |
|---|---|---:|---:|---:|---:|---|
| Validation Setup (`support_cache_v5.json`) | Completed | `30` (`12` Chat + `18` Embed) | `0` | *(in setup)* | *(in setup)* | `not_reported` |
| Prevention Validation `ALL` (`20 × 5`) | Completed | `178` | `0` | `1,009,530` | `565,365` | `not_reported` |
| Discovery Validation (`36`) | Completed | `107` | `3` | `234,153` | `216,702` | `not_reported` |
| Discovery Held-Out Test (`60`) | Completed | `174` | `0` | `395,295` | `364,959` | `not_reported` |
| Prevention Held-Out Test (`A/B/C/D_NO_CARDS 34/40`) | Checkpointed (`HTTP 429`) | `292` (+`9` prior failed) | `6` | `989,790` | `717,543` | `not_reported` |
| Stability (`12 × 2` remaining) | `NOT_RUN` (`HTTP 429`) | `0` | `0` | `0` | `0` | `not_applicable` |
| **Total Stage 2 Live Execution** | **3/5 Complete, 1 Checkpointed, 1 Blocked** | **`781`** | **`9`** | **`2,628,768`** | **`1,864,569`** | **`not_reported`** |

---

## 7. Actionable Engineering Findings for Post-Stage-2

1. **Fix `InvalidOperationException` in `OpenAiProviderClient.ParseAndValidateExtractionPayload`:** Guard `JsonElement.ValueKind == JsonValueKind.String` before `.GetString()` (or coerce integer `schemaVersion`) and map schema mismatches to retryable `503 AI_INVALID_SCHEMA`, plus retry HTTP `408` as transient. This alone would eliminate `100%` of the `InvalidOperationException` failures observed across Discovery (`5/96`) and Prevention (`10/254`).
2. **Recalibrate `PatternCoverageThreshold` (`0.65`) for `gemini-embedding-001`:** See [V5_DISCOVERY_EVALUATION_REPORT.md](V5_DISCOVERY_EVALUATION_REPORT.md) Section 3.5.
3. **Deduplication Key Robustness:** Consider hashing normalized source text independently of LLM descriptor phrasing (or using a near-duplicate vector threshold `>= 0.98`) in `ReportClusteringService` so identical reports are reliably deduplicated.

---

## 8. Reproducibility & Resume Commands

```powershell
# Validation ALL (completed)
dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- `
  --dataset v5 --split validation --baseline ALL --mode live `
  --support-cache evaluation/results_v5/support_cache_v5.json `
  --out-dir evaluation/results_v5/run-20261129-113106-v5-all-validation-live

# Resume Held-Out Test ALL from intact checkpoint (52 Chat + 6 Embed calls remaining)
dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- `
  --dataset v5 --split test --baseline ALL --mode live `
  --frozen-config evaluation/results_v5/frozen_config_v5.json `
  --support-cache evaluation/results_v5/support_cache_v5.json `
  --resume-dir evaluation/results_v5/run-20261129-141605-v5-all-test-live

# Stability (48 Chat + 24 Embed calls, pairs against Validation Run 1)
dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- `
  --task stability --dataset v5 --split validation --mode live `
  --frozen-config evaluation/results_v5/frozen_config_v5.json `
  --support-cache evaluation/results_v5/support_cache_v5.json `
  --baseline-run-dir evaluation/results_v5/run-20261129-113106-v5-all-validation-live `
  --out-dir evaluation/results_v5/stab-v5-validation-live
```
