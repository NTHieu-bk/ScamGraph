# ScamGraph V4 Evaluation Summary — `run-20261128-064452-v2-d-validation-live`

- **Dataset:** `v2` (`153b05ffae0fdce106fdb9026a2ac15697d2adf8c130458c5395ea003fe5da65`) | **Split:** `validation` | **AI Mode:** `live`
- **Methodology Note:** `Decided*` metrics evaluate binary decisions (`suspicious` vs `no_clear_indicators`), never treating `insufficient_information` (abstain) or `failed` (error) as True Negatives. `PessF1` / `WorstF1` report all-sample bounds. Candidate evidence pair matching is a shared deterministic HMAC step across A/C/D.

| Baseline | N | Coverage | Abstain | Error | Decided F1 | All-Sample Pess F1 | Decided FPR | Pat Recall@5 | Evid Pair F1 | Quote Grounded | Med/P95 (ms) | Cost/Report |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `D_NO_CARDS` | 8 | 0.8750 | 0.1250 | 0.0000 | 1.0000 | 1.0000 | 0.0000 | N/A | 1.0000 | 1.0000 | 4128/4900 | N/A |
| `D` | 8 | 0.8750 | 0.1250 | 0.0000 | 1.0000 | 1.0000 | 0.0000 | 1.0000 | 1.0000 | 1.0000 | 4391/5748 | N/A |
