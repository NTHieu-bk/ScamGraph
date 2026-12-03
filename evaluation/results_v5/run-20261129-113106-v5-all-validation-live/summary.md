# ScamGraph V4/V5 Evaluation Summary — `run-20261129-113106-v5-all-validation-live`

- **Dataset:** `v5` (`00fcc6fcbc77228a1e1b902424823a527f791754b329aac33930ca6a0ed15743`) | **Split:** `validation` | **AI Mode:** `live`
- **Methodology Note:** `Decided*` binary metrics (`TP/FP/TN/FN`) evaluate strictly over decided **non-ambiguous** samples (`DecidedNonAmbig = TP+FP+TN+FN`); ambiguous samples are tracked separately (`DecidedAmbig`, `AbstainAmbig`) and never counted in binary confusion. `insufficient_information` (abstain) and `failed` (error) are never treated as True Negatives. Embedding usage is marked `not_reported` when the provider omits usage fields.

| Baseline | N (NonAmbig/Ambig) | Coverage (DecNonAmbig/DecAmbig) | Abstain | Error | TP/FP/TN/FN | Decided F1 | All-Sample Pess F1 | Decided FPR | All-Benign FPR | Pat Recall@5 | Evid Pair F1 | Quote Grounded | Med/P95 (ms) | Embed Usage | Logical/HTTP (Retries) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `A` | 20 (18/2) | 1.0000 (18/2) | 0.0000 (0) | 0.0000 (0) | 0/1/6/11 | N/A | N/A | 0.1429 | 0.1429 | N/A | N/A | 1.0000 | 0/0 | not_applicable | 0/0 (0) |
| `B` | 20 (18/2) | 0.8500 (17/0) | 0.1500 (3) | 0.0000 (0) | 10/0/7/0 | 1.0000 | 0.9524 | 0.0000 | 0.0000 | N/A | N/A | 1.0000 | 23554/31647 | not_applicable | 40/40 (0) |
| `C` | 20 (18/2) | 0.8000 (16/0) | 0.1500 (3) | 0.0500 (1) | 10/0/6/0 | 1.0000 | 0.9524 | 0.0000 | 0.0000 | 1.0000 | N/A | 1.0000 | 28205/37353 | not_reported | 60/60 (0) |
| `D_NO_CARDS` | 20 (18/2) | 0.8000 (16/0) | 0.1500 (3) | 0.0500 (1) | 9/0/7/0 | 1.0000 | 0.9000 | 0.0000 | 0.0000 | N/A | N/A | 1.0000 | 27469/34481 | not_reported | 58/58 (0) |
| `D` | 20 (18/2) | 0.8000 (16/0) | 0.1500 (3) | 0.0500 (1) | 9/0/7/0 | 1.0000 | 0.9000 | 0.0000 | 0.0000 | 0.7500 | N/A | 0.9796 | 30680/45421 | not_reported | 58/20 (0) |
