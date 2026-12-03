# ScamGraph V5 — Discovery Engine Evaluation Report (M6 Stage 2)

> **Status:** **100% COMPLETE** across both Validation (`36` reports) and Held-Out Test (`60` reports) using the real live Hybrid AI pipeline and real `ReportClusteringService`.  
> **Scope:** M6 Stage 2 (Optimized Execution — Phương án 1). Production Discovery thresholds (`0.78 / 0.65`) were **NOT** modified during Stage 2.  
> **Frozen V4 Baseline:** Untouched (`IMPLEMENT.md`, `evaluation/results/*`, V4 datasets/manifests unchanged).

---

## 1. Executive Summary

We evaluated the ScamGraph V5 Discovery Engine end-to-end on `96` synthetic Vietnamese reports (`36` Validation + `60` Held-Out Test) spanning `12` cohesive scam behavior families (`5` known, `7` novel), duplicate reports, complete-link chain traps, shared-ID decoys, singleton scams, cohesive benign controls, hard negatives, and insufficient-information abstentions.

Every report was processed through the **full real Protect pipeline** (`Extract → Embed → Assess`, zero ground-truth risk leakage) using the Hybrid AI Provider (`gemini-3.8-flash` via `1gw.gwai.cloud` AnthropicMessages + `gemini-embedding-001` 1536-dim via Google AI Studio), then clustered with the **production `ReportClusteringService`** (`0` AI calls per scan).

### Headline Findings
1. **Cold-Start Discovery (`IntraClusterThreshold = 0.78`, Empty KB) is strong and safe:**
   - **Validation (`36` reports):** Surfaced **`4/4` (`100%`)** cohesive families (`Pair F1 = 0.6047`, `Mean Purity = 0.8667`, **`0` benign false discoveries** across `5` cohesive benign controls + `4` hard negatives + `3` insufficient-info, scan latency `80 ms`).
   - **Held-Out Test (`60` reports):** Surfaced **`7/8`** cohesive families including **`5/5` (`100%`) novel families** (`Pair F1 = 0.7586`, `Mean Purity = 0.8833`, **`0` benign false discoveries** across `6` cohesive benign controls + `6` hard negatives + `4` insufficient-info, scan latency `117 ms`). The single missed known family (`DISC_FAM_K04_BNK`) failed to reach `MinClusterSize = 3` only because the LLM abstained on `2/4` members.
2. **Critical Actionable Calibration Finding — `PatternCoverageThreshold = 0.65` Suppresses 100% of Novel Families under `gemini-embedding-001`:**
   - Replicated identically on **both Validation and Held-Out Test** (and confirmed by the Oracle-Assisted Diagnostic): when the 6 approved support Pattern Cards are active, `ReportClusteringService` finds the exact same `4` (Validation) and `7` (Held-Out Test) cohesive clusters (`KnownFamilySuppressionRate = 1.0000`), but suppresses **all novel clusters (`CandidatesSurfaced = 0`, `NovelFamilyRecall = 0.0000`)**.
   - **Validation-Only Offline Root-Cause Analysis (0 AI calls):** On `gemini-embedding-001` (`1536` dims) with `desc-v1` Vietnamese structured descriptors, the baseline cosine similarity between *unrelated* Vietnamese scam families sits around **`0.73–0.76`**. Validation cluster centroids vs the 6 support cards measured:
     - Known `DISC_FAM_K01_JOB`: `maxSim = 0.8870` (`V5-PAT-JOB-01`; 2nd closest `0.7395`)
     - Known `DISC_FAM_K02_REF`: `maxSim = 0.8933` (`V5-PAT-REF-02`; 2nd closest `0.7571`)
     - Novel `DISC_FAM_N02_EVISA`: `maxSim = 0.7551` (`V5-PAT-IMP-03`)
     - Novel `DISC_FAM_N01_ESIM`: `maxSim = 0.8642` (`V5-PAT-BNK-04` — high semantic overlap with bank/OTP takeover, yet still below known families `0.8870–0.8933`)
   - **Recommendation for Post-Stage-2 / Stage 3-4 Review (not applied in Stage 2):** Recalibrate `PatternCoverageThreshold` for `gemini-embedding-001` (or introduce margin-based coverage / per-embedding-model calibration) on Validation only, then re-verify on Held-Out Test.
3. **Engineering Safety Guards Verified:**
   - **Zero Scan AI Calls:** `0` chat/embedding HTTP calls during clustering scans (`28–117 ms` wall time).
   - **Deterministic Repeatability:** `deterministicRepeatMatched = true` on both splits.
   - **Invalid Vector Guard:** `2/2` injected corrupted vectors cleanly skipped (`invalidGuardPassed = true`) on both splits.
4. **Honest Limitations Observed:**
   - **Duplicate Suppression Variance:** `ReportClusteringService.ComputeContentDedupKey` hashes `normalizedSource + "\n---\n" + normalizedDescriptor`. Because the LLM produces slight wording variations when re-extracting identical source text, duplicate suppression caught `0/2` on Validation and `1/3` on Held-Out Test.
   - **Extraction Parser Fragility (~5.2% failure rate):** `5/96` reports (`2` Validation, `3` Held-Out Test) failed extraction with `InvalidOperationException` due to `OpenAiProviderClient.ParseAndValidateExtractionPayload` calling `JsonElement.GetString()` without checking `ValueKind == JsonValueKind.String` (e.g., numeric `"schemaVersion": 1`).

---

## 2. Dataset & Frozen Configuration Provenance

| Field | Value |
|---|---|
| Dataset file | `evaluation/data/discovery_v5.jsonl` (`96` reports: `36` Validation + `60` Held-Out Test) |
| Dataset LF SHA-256 | `6b6f36b56655745acc2cd9601f02584c4ac703c1abcb5e92af8145a5ce38013c` |
| Support cards file | `evaluation/data/support_pattern_cards_v5.json` (`6` approved cards from support split) |
| Support cards LF SHA-256 | `4584f8f03985948665436f68b028c527af1a3f13a0bb7c3f52d26beb57ecf90f` |
| Frozen config file | `evaluation/results_v5/frozen_config_v5.json` (frozen **before** Held-Out Test) |
| Frozen `configSha256` | `11b53a7356f1facdd1e336c794f6603d859b3644fce4082b6d42acf9a32de225` |
| Chat provider / model | `https://1gw.gwai.cloud/v1` (`AnthropicMessages`), `gemini-3.8-flash` (`modelIdentityUnverifiedViaGateway = true`), `max_tokens = 4096` |
| Embedding provider / model | `https://generativelanguage.googleapis.com/v1beta/openai`, `gemini-embedding-001` (`1536` dims), `minEmbeddingSpacingMs = 1000` |
| Discovery thresholds | `IntraClusterThreshold = 0.78`, `PatternCoverageThreshold = 0.65`, `MinClusterSize = 3` |
| Source commit | `cf44620` (+ Stage 2A–2D uncommitted EvalRunner & HTTP hardening) |

### Dataset Composition (`manifest_v5.json`)
- **Validation (`36` reports, `4` cohesive families):** `8` known scam (`K01_JOB`, `K02_REF`), `8` novel scam (`N01_ESIM`, `N02_EVISA`), `2` duplicates, `3` chain traps, `3` shared-ID decoys, `5` cohesive benign controls, `4` hard negatives, `3` insufficient info.
- **Held-Out Test (`60` reports, `8` cohesive families):** `13` known scam (`K03_GOV`, `K04_BNK`, `K05_INV`), `21` novel scam (`N03_TAXAPP`, `N04_SCHOLAR`, `N05_ESCROW`, `N06_UTILITY`, `N07_CHARITY`), `3` duplicates, `3` chain traps, `2` shared-ID decoys, `2` singleton scams, `6` cohesive benign controls, `6` hard negatives, `4` insufficient info.

---

## 3. Main Results: Validation vs Held-Out Test

### 3.1 Scenario A (Cold-Start, Empty KB, `IntraClusterThreshold = 0.78`)

| Metric | Validation (`36` reports) | Held-Out Test (`60` reports) |
|---|---|---|
| Artifact | `evaluation/results_v5/disc-v5-20261129-132544-validation-live/discovery_metrics.json` | `evaluation/results_v5/disc-v5-20261129-134253-test-live/discovery_metrics.json` |
| Eligible / Scanned Reports | `34 / 36` (`2` failed analysis) | `56 / 60` (`3` failed analysis, `1` dedup suppressed) |
| Ground-Truth Cohesive Families | `4` | `8` |
| **Cohesive Clusters Surfaced** | **`4 / 4`** | **`7 / 8`** (`5/5` novel families!) |
| Candidate Pair Precision | `0.6842` (`13 / 19`) | `0.7333` (`44 / 60`) |
| Candidate Pair Recall | `0.5417` (`13 / 24`) | `0.7857` (`44 / 56`) |
| **Candidate Pair F1** | **`0.6047`** | **`0.7586`** |
| **Mean Cluster Purity** | **`0.8667`** | **`0.8833`** |
| Novel Family Recall (Cold-Start) | `1.0000` (`2 / 2`) | `1.0000` (`5 / 5`) |
| **Benign False Discovery Candidates** | **`0`** | **`0`** |
| Duplicate Reports Suppressed | `0` | `1` |
| Scan Latency (AI calls = `0`) | `80 ms` | `117 ms` |

#### Cold-Start Surfaced Clusters Breakdown

**Validation (`4/4` families):**
| Cluster Fingerprint | Dominant Family | Size | Purity | Min Cohesion | Mean Sim | Benign Members |
|---|---|---:|---:|---:|---:|---:|
| `1c9efa3f6b5c` | `DISC_FAM_N01_ESIM` (Novel) | `5` | `0.8000` | `0.8625` | `0.8876` | `0` |
| `b32b5c9f4581` | `DISC_FAM_K01_JOB` (Known) | `3` | `1.0000` | `0.8539` | `0.8602` | `0` |
| `9262e8c8605d` | `DISC_FAM_K02_REF` (Known) | `3` | `1.0000` | `0.8133` | `0.8236` | `0` |
| `81ebcee15bb5` | `DISC_FAM_N02_EVISA` (Novel) | `3` | `0.6667` | `0.7916` | `0.8490` | `0` |

**Held-Out Test (`7/8` families — `5/5` novel + `2/3` known):**
| Cluster Fingerprint | Dominant Family | Size | Purity | Min Cohesion | Mean Sim | Benign Members |
|---|---|---:|---:|---:|---:|---:|
| `21a374014249` | `DISC_FAM_N03_TAXAPP` (Novel) | `6` | `0.8333` | `0.7956` | `0.8470` | `0` |
| `c5be28642bf2` | `DISC_FAM_N06_UTILITY` (Novel) | `5` | `0.8000` | `0.8356` | `0.8867` | `0` |
| `abb139c3a1d8` | `DISC_FAM_N04_SCHOLAR` (Novel) | `5` | `0.8000` | `0.8298` | `0.8738` | `0` |
| `8735136b689f` | `DISC_FAM_K03_GOV` (Known) | `5` | `1.0000` | `0.8030` | `0.8347` | `0` |
| `310ddcf88fd8` | `DISC_FAM_N07_CHARITY` (Novel) | `4` | `0.7500` | `0.8057` | `0.8271` | `0` |
| `d2f2fd12488d` | `DISC_FAM_N05_ESCROW` (Novel) | `4` | `1.0000` | `0.8040` | `0.8451` | `0` |
| `950a31ccc7f2` | `DISC_FAM_K05_INV` (Known) | `3` | `1.0000` | `0.7827` | `0.7978` | `0` |

*Note on `DISC_FAM_K04_BNK`:* Not surfaced because `2/4` members were classified as `insufficient_information` by the LLM (`known_scam` abstains = `2` on Test), leaving `< 3` suspicious members.

---

### 3.2 Scenario B (Populated KB — 6 Active Support Pattern Cards, `PatternCoverageThreshold = 0.65`)

| Metric | Validation (`36`) | Held-Out Test (`60`) | Oracle Diagnostic (Test, NOT Production) |
|---|---:|---:|---:|
| Cohesive Clusters Formed Internally | `4` | `7` | `7` |
| Known Family Suppression Rate | `1.0000` | `1.0000` | `1.0000` |
| Known Family False Discovery Count | `0` | `0` | `0` |
| Benign False Discovery Candidates | `0` | `0` | `0` |
| **Candidates Surfaced (Novel)** | **`0`** | **`0`** | **`0`** |
| **Novel Family Recall** | **`0.0000`** (`0/2`) | **`0.0000`** (`0/5`) | **`0.0000`** (`0/5`) |
| Scan Latency (AI calls = `0`) | `28 ms` | `92 ms` | `66 ms` |

**Diagnosis:** Because the Oracle-Assisted Diagnostic (which substitutes ground-truth `RiskLevel` to remove LLM classification noise) produces the exact same `0` surfaced candidates, this is **100% an embedding-space threshold calibration mismatch**, not an LLM classification or clustering failure.

---

### 3.3 Scenario C (Repeatability & Invalid-Vector Guards)

| Check | Validation | Held-Out Test |
|---|---|---|
| Deterministic Repeat Matched (`2×` scan) | `true` | `true` |
| Corrupted/Invalid Vectors Injected | `2` | `2` |
| Invalid Vectors Safely Skipped | `2` | `2` |
| `invalidGuardPassed` | `true` | `true` |

---

### 3.4 Scenario D (Validation-Only Threshold Sweep)

*Executed strictly on Validation (`36` reports); **not run** on Held-Out Test (`scenarioD_ValidationThresholdSweep: "not_run_on_held_out_test"`).*

| `IntraClusterThreshold` | Cold-Start Clusters | Cold-Start Pair F1 | Cold-Start Purity | Populated KB Novel Recall (`cov=0.65`) | Benign False Candidates |
|---:|---:|---:|---:|---:|---:|
| `0.74` | `4` | `0.6531` | `0.8042` | `0.0000` | `0` |
| **`0.78` (Frozen)** | **`4`** | **`0.6047`** | **`0.8667`** | **`0.0000`** | **`0`** |
| `0.82` | `2` | `0.4865` | `0.9000` | `0.0000` | `0` |

`0.78` remains the best purity/recall trade-off for `IntraClusterThreshold` (`+6.25 pp` purity over `0.74` while retaining all `4/4` clusters, whereas `0.82` drops to `2/4` clusters).

### 3.5 Validation-Only Offline Coverage Diagnostic (0 AI Calls)

Computing exact cosine similarity between each Validation Scenario A cluster centroid (`checkpoint_discovery_analyses.jsonl`) and the 6 cached support Pattern Card vectors (`support_cache_v5.json`) with **0 AI calls**:

| Validation Cluster | Family Type | Max Cosine vs 6 Support Cards | Closest Support Card | 2nd Closest | 3rd Closest |
|---|---|---:|---|---|---|
| `DISC_FAM_K01_JOB` | Known | **`0.8870`** | `V5-PAT-JOB-01` | `0.7395` (`REF-02`) | `0.7259` (`FAM-06`) |
| `DISC_FAM_K02_REF` | Known | **`0.8933`** | `V5-PAT-REF-02` | `0.7571` (`IMP-03`) | `0.7555` (`FAM-06`) |
| `DISC_FAM_N01_ESIM` | Novel | `0.8642` | `V5-PAT-BNK-04` | `0.8367` (`IMP-03`) | `0.8138` (`FAM-06`) |
| `DISC_FAM_N02_EVISA` | Novel | `0.7551` | `V5-PAT-IMP-03` | `0.7501` (`JOB-01`) | `0.7460` (`FAM-06`) |

**Key takeaway:** Under `gemini-embedding-001`, unrelated Vietnamese scam descriptors have a cosine floor of `~0.73–0.76`. Production `PatternCoverageThreshold = 0.65` sits *below* the cross-family noise floor and therefore marks every novel scam cluster as "already covered".

---

## 4. Per-Role Risk Classification & Error Transparency

| Role | Validation (`Sus / NoClr / Abst / Fail`) | Held-Out Test (`Sus / NoClr / Abst / Fail`) |
|---|---|---|
| `known_scam` | `7 / 0 / 0 / 1` (8) | `10 / 0 / 2 / 1` (13) |
| `novel_scam` | `7 / 0 / 0 / 1` (8) | `20 / 0 / 0 / 1` (21) |
| `duplicate` | `2 / 0 / 0 / 0` (2) | `3 / 0 / 0 / 0` (3) |
| `chain_trap` | `3 / 0 / 0 / 0` (3) | `2 / 0 / 0 / 1` (3) |
| `shared_id_decoy` | `2 / 1 / 0 / 0` (3) | `1 / 0 / 1 / 0` (2) |
| `singleton_scam` | `—` | `2 / 0 / 0 / 0` (2) |
| `benign_cohesive_control` | `0 / 5 / 0 / 0` (5) | `0 / 6 / 0 / 0` (6) |
| `hard_negative` | `0 / 4 / 0 / 0` (4) | `0 / 6 / 0 / 0` (6) |
| `insufficient_info` | `0 / 0 / 3 / 0` (3) | `0 / 1 / 3 / 0` (4) |

- **Zero false positives** on all `11` cohesive benign controls and `10` hard negatives across both splits (`0/21` suspicious!).
- **Failed analyses (`5/96` = `5.2%`):**
  - Validation (`2`): `DISC-VAL-03` (`known_scam`), `DISC-VAL-16` (`novel_scam`) — both `InvalidOperationException`.
  - Held-Out Test (`3`): `DISC-TST-11` (`known_scam`), `DISC-TST-34` (`novel_scam`), `DISC-TST-40` (`chain_trap`) — all `InvalidOperationException`.

---

## 5. Provider Call, Token & Latency Accounting

| Metric | Discovery Validation (`36`) | Discovery Held-Out Test (`60`) |
|---|---:|---:|
| Wall Time (UTC) | `13:25:44 → 13:42:23` (~16.6 min) | `13:42:53 → 14:15:45` (~32.9 min) |
| Succeeded / Failed Analyses | `34 / 2` (`32` 1st-pass, `2` after retry) | `57 / 3` (`57` 1st-pass, `0` after retry) |
| Support Card Setup Embed Calls | `0` (reused `support_cache_v5.json`) | `0` (reused `support_cache_v5.json`) |
| Physical HTTP Calls | `107` | `174` |
| Retry Calls | `3` (`AI_TRUNCATED_OUTPUT`) | `0` |
| Chat Prompt Tokens | `234,153` | `395,295` |
| Chat Completion Tokens *(incl. gateway `thinking_tokens`)* | `216,702` | `364,959` |
| Embedding Token Usage | `not_reported` (omitted by Google OpenAI-compat endpoint) | `not_reported` |
| Median / P95 Report Analysis Latency | `24,189 ms` / `71,801 ms` | `24,779 ms` / `31,954 ms` |
| Scan AI Calls per Scan | `0` | `0` |

---

## 6. Reproducibility Commands

```powershell
# Validation (36 reports, reuses support_cache_v5.json)
dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- `
  --task discovery --dataset v5 --split validation --mode live `
  --support-cache evaluation/results_v5/support_cache_v5.json `
  --out-dir evaluation/results_v5/disc-v5-20261129-132544-validation-live

# Held-Out Test (60 reports, strict frozen_config_v5.json)
dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- `
  --task discovery --dataset v5 --split test --mode live `
  --frozen-config evaluation/results_v5/frozen_config_v5.json `
  --support-cache evaluation/results_v5/support_cache_v5.json `
  --out-dir evaluation/results_v5/disc-v5-20261129-134253-test-live
```
