# ScamGraph V4 Evaluation Summary — `run-20261128-064202-v2-d-validation-live`

- **Dataset:** `v2` (`153b05ffae0fdce106fdb9026a2ac15697d2adf8c130458c5395ea003fe5da65`) | **Split:** `validation` | **AI Mode:** `live`
- **Methodology Note:** `Decided*` metrics evaluate binary decisions (`suspicious` vs `no_clear_indicators`), never treating `insufficient_information` (abstain) or `failed` (error) as True Negatives. `PessF1` / `WorstF1` report all-sample bounds. Candidate evidence pair matching is a shared deterministic HMAC step across A/C/D.

| Baseline | N | Coverage | Abstain | Error | Decided F1 | All-Sample Pess F1 | Decided FPR | Pat Recall@5 | Evid Pair F1 | Quote Grounded | Med/P95 (ms) | Cost/Report |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `D_NO_CARDS` | 8 | 0.1250 | 0.0000 | 0.8750 | 1.0000 | 0.4000 | N/A | N/A | 1.0000 | 1.0000 | 31796/31796 | N/A |
| `D` | 8 | 0.0000 | 0.0000 | 1.0000 | N/A | N/A | N/A | 0.0000 | 1.0000 | N/A | 0/0 | N/A |
