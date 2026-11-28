# ScamGraph V4/V5 Evaluation Summary — `run-20261128-065859-v1-all-validation-live`

- **Dataset:** `v1` (`46e64c674d137319a94690262c6ec830c19f6a454420d8363a4eda142a3f47ee`) | **Split:** `validation` | **AI Mode:** `live`
- **Methodology Note:** `Decided*` binary metrics (`TP/FP/TN/FN`) evaluate strictly over decided **non-ambiguous** samples (`DecidedNonAmbig = TP+FP+TN+FN`); ambiguous samples are tracked separately (`DecidedAmbig`, `AbstainAmbig`) and never counted in binary confusion. `insufficient_information` (abstain) and `failed` (error) are never treated as True Negatives. Embedding usage is marked `not_reported` when the provider omits usage fields.

| Baseline | N (NonAmbig/Ambig) | Coverage (DecNonAmbig/DecAmbig) | Abstain | Error | TP/FP/TN/FN | Decided F1 | All-Sample Pess F1 | Decided FPR | Pat Recall@5 | Evid Pair F1 | Quote Grounded | Med/P95 (ms) | Embed Usage | Logical/HTTP (Retries) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `A` | 25 (24/1) | 1.0000 (24/1) | 0.0000 (0) | 0.0000 (0) | 17/3/1/3 | 0.8500 | 0.8500 | 0.7500 | N/A | 1.0000 | 1.0000 | 0/0 | not_applicable | 0/0 (0) |
| `B` | 25 (24/1) | 1.0000 (24/1) | 0.0000 (0) | 0.0000 (0) | 20/0/4/0 | 1.0000 | 1.0000 | 0.0000 | N/A | N/A | 1.0000 | 10301/10949 | not_applicable | 50/50 (0) |
| `C` | 25 (24/1) | 1.0000 (24/1) | 0.0000 (0) | 0.0000 (0) | 20/0/4/0 | 1.0000 | 1.0000 | 0.0000 | 1.0000 | 1.0000 | 1.0000 | 10442/10848 | not_reported | 75/75 (0) |
| `D_NO_CARDS` | 25 (24/1) | 1.0000 (24/1) | 0.0000 (0) | 0.0000 (0) | 20/0/4/0 | 1.0000 | 1.0000 | 0.0000 | N/A | 1.0000 | 1.0000 | 10426/29584 | not_reported | 75/80 (7) |
| `D` | 25 (24/1) | 1.0000 (24/1) | 0.0000 (0) | 0.0000 (0) | 20/0/4/0 | 1.0000 | 1.0000 | 0.0000 | 1.0000 | 1.0000 | 1.0000 | 11222/19349 | not_reported | 75/29 (4) |
