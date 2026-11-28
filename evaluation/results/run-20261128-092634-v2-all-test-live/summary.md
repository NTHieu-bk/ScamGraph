# ScamGraph V4/V5 Evaluation Summary — `run-20261128-092634-v2-all-test-live`

- **Dataset:** `v2` (`153b05ffae0fdce106fdb9026a2ac15697d2adf8c130458c5395ea003fe5da65`) | **Split:** `test` | **AI Mode:** `live`
- **Methodology Note:** `Decided*` binary metrics (`TP/FP/TN/FN`) evaluate strictly over decided **non-ambiguous** samples (`DecidedNonAmbig = TP+FP+TN+FN`); ambiguous samples are tracked separately (`DecidedAmbig`, `AbstainAmbig`) and never counted in binary confusion. `insufficient_information` (abstain) and `failed` (error) are never treated as True Negatives. Embedding usage is marked `not_reported` when the provider omits usage fields.

| Baseline | N (NonAmbig/Ambig) | Coverage (DecNonAmbig/DecAmbig) | Abstain | Error | TP/FP/TN/FN | Decided F1 | All-Sample Pess F1 | Decided FPR | Pat Recall@5 | Evid Pair F1 | Quote Grounded | Med/P95 (ms) | Embed Usage | Logical/HTTP (Retries) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `A` | 12 (10/2) | 1.0000 (10/2) | 0.0000 (0) | 0.0000 (0) | 1/1/3/5 | 0.2500 | 0.2500 | 0.2500 | N/A | 1.0000 | N/A | 0/0 | not_applicable | 0/0 (0) |
| `B` | 12 (10/2) | 0.9167 (10/1) | 0.0833 (1) | 0.0000 (0) | 6/0/4/0 | 1.0000 | 1.0000 | 0.0000 | N/A | N/A | 0.9375 | 10332/12742 | not_applicable | 24/24 (0) |
| `C` | 12 (10/2) | 0.9167 (10/1) | 0.0833 (1) | 0.0000 (0) | 6/0/4/0 | 1.0000 | 1.0000 | 0.0000 | 1.0000 | 1.0000 | 1.0000 | 10332/12280 | not_reported | 36/36 (0) |
| `D_NO_CARDS` | 12 (10/2) | 0.9167 (10/1) | 0.0833 (1) | 0.0000 (0) | 6/0/4/0 | 1.0000 | 1.0000 | 0.0000 | N/A | 1.0000 | 0.9688 | 10574/11476 | not_reported | 36/36 (0) |
| `D` | 12 (10/2) | 0.9167 (10/1) | 0.0833 (1) | 0.0000 (0) | 6/0/4/0 | 1.0000 | 1.0000 | 0.0000 | 1.0000 | 1.0000 | 0.9688 | 10906/12678 | not_reported | 36/12 (0) |
