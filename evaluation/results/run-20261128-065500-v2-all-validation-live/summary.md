# ScamGraph V4/V5 Evaluation Summary — `run-20261128-065500-v2-all-validation-live`

- **Dataset:** `v2` (`153b05ffae0fdce106fdb9026a2ac15697d2adf8c130458c5395ea003fe5da65`) | **Split:** `validation` | **AI Mode:** `live`
- **Methodology Note:** `Decided*` binary metrics (`TP/FP/TN/FN`) evaluate strictly over decided **non-ambiguous** samples (`DecidedNonAmbig = TP+FP+TN+FN`); ambiguous samples are tracked separately (`DecidedAmbig`, `AbstainAmbig`) and never counted in binary confusion. `insufficient_information` (abstain) and `failed` (error) are never treated as True Negatives. Embedding usage is marked `not_reported` when the provider omits usage fields.

| Baseline | N (NonAmbig/Ambig) | Coverage (DecNonAmbig/DecAmbig) | Abstain | Error | TP/FP/TN/FN | Decided F1 | All-Sample Pess F1 | Decided FPR | Pat Recall@5 | Evid Pair F1 | Quote Grounded | Med/P95 (ms) | Embed Usage | Logical/HTTP (Retries) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `A` | 8 (6/2) | 1.0000 (6/2) | 0.0000 (0) | 0.0000 (0) | 0/0/2/4 | N/A | N/A | 0.0000 | N/A | 1.0000 | N/A | 0/0 | not_applicable | 0/0 (0) |
| `B` | 8 (6/2) | 0.8750 (6/1) | 0.1250 (1) | 0.0000 (0) | 4/0/2/0 | 1.0000 | 1.0000 | 0.0000 | N/A | N/A | 0.9500 | 5540/18643 | not_applicable | 16/18 (2) |
| `C` | 8 (6/2) | 0.7500 (6/0) | 0.2500 (2) | 0.0000 (0) | 4/0/2/0 | 1.0000 | 1.0000 | 0.0000 | 1.0000 | 1.0000 | 1.0000 | 5726/19519 | not_reported | 24/26 (2) |
| `D_NO_CARDS` | 8 (6/2) | 0.7500 (6/0) | 0.2500 (2) | 0.0000 (0) | 4/0/2/0 | 1.0000 | 1.0000 | 0.0000 | N/A | 1.0000 | 0.9600 | 6088/9952 | not_reported | 24/25 (1) |
| `D` | 8 (6/2) | 0.7500 (6/0) | 0.2500 (2) | 0.0000 (0) | 4/0/2/0 | 1.0000 | 1.0000 | 0.0000 | 1.0000 | 1.0000 | 0.9600 | 6621/10471 | not_reported | 24/8 (0) |
