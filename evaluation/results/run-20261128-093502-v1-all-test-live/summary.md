# ScamGraph V4/V5 Evaluation Summary — `run-20261128-093502-v1-all-test-live`

- **Dataset:** `v1` (`46e64c674d137319a94690262c6ec830c19f6a454420d8363a4eda142a3f47ee`) | **Split:** `test` | **AI Mode:** `live`
- **Methodology Note:** `Decided*` binary metrics (`TP/FP/TN/FN`) evaluate strictly over decided **non-ambiguous** samples (`DecidedNonAmbig = TP+FP+TN+FN`); ambiguous samples are tracked separately (`DecidedAmbig`, `AbstainAmbig`) and never counted in binary confusion. `insufficient_information` (abstain) and `failed` (error) are never treated as True Negatives. Embedding usage is marked `not_reported` when the provider omits usage fields.

| Baseline | N (NonAmbig/Ambig) | Coverage (DecNonAmbig/DecAmbig) | Abstain | Error | TP/FP/TN/FN | Decided F1 | All-Sample Pess F1 | Decided FPR | Pat Recall@5 | Evid Pair F1 | Quote Grounded | Med/P95 (ms) | Embed Usage | Logical/HTTP (Retries) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `A` | 45 (42/3) | 1.0000 (42/3) | 0.0000 (0) | 0.0000 (0) | 26/6/6/4 | 0.8387 | 0.8387 | 0.5000 | N/A | 1.0000 | 1.0000 | 0/0 | not_applicable | 0/0 (0) |
| `B` | 45 (42/3) | 1.0000 (42/3) | 0.0000 (0) | 0.0000 (0) | 30/0/12/0 | 1.0000 | 1.0000 | 0.0000 | N/A | N/A | 0.9829 | 10097/12112 | not_applicable | 90/90 (0) |
| `C` | 45 (42/3) | 1.0000 (42/3) | 0.0000 (0) | 0.0000 (0) | 30/0/12/0 | 1.0000 | 1.0000 | 0.0000 | 0.9667 | 1.0000 | 0.9706 | 12248/17150 | not_reported | 135/135 (0) |
| `D_NO_CARDS` | 45 (42/3) | 0.9778 (41/3) | 0.0222 (1) | 0.0000 (0) | 29/0/12/0 | 1.0000 | 0.9831 | 0.0000 | N/A | 1.0000 | 0.9909 | 11072/13170 | not_reported | 135/135 (0) |
| `D` | 45 (42/3) | 1.0000 (42/3) | 0.0000 (0) | 0.0000 (0) | 30/1/11/0 | 0.9836 | 0.9836 | 0.0833 | 1.0000 | 1.0000 | 1.0000 | 11525/14228 | not_reported | 135/45 (0) |
