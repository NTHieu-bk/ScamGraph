# ScamGraph V4 Evaluation Summary — `run-20261127-174331-v2-all-validation-MOCK-SMOKE`

- **Dataset:** `v2` (`153b05ffae0fdce106fdb9026a2ac15697d2adf8c130458c5395ea003fe5da65`) | **Split:** `validation` | **AI Mode:** `mock_smoke`
- **Methodology Note:** `Decided*` metrics evaluate binary decisions (`suspicious` vs `no_clear_indicators`), never treating `insufficient_information` (abstain) or `failed` (error) as True Negatives. `PessF1` / `WorstF1` report all-sample bounds. Candidate evidence pair matching is a shared deterministic HMAC step across A/C/D.

| Baseline | N | Coverage | Abstain | Error | Decided F1 | All-Sample Pess F1 | Decided FPR | Pat Recall@5 | Evid Pair F1 | Quote Grounded | Med/P95 (ms) | Cost/Report |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `A` | 8 | 1.0000 | 0.0000 | 0.0000 | N/A | N/A | 0.0000 | N/A | 1.0000 | N/A | 0/0 | N/A |
| `B` | 8 | 0.2500 | 0.7500 | 0.0000 | 1.0000 | 0.6667 | N/A | N/A | N/A | 1.0000 | 0/5 | N/A |
| `C` | 8 | 0.2500 | 0.7500 | 0.0000 | 1.0000 | 0.6667 | N/A | 1.0000 | 1.0000 | 1.0000 | 0/0 | N/A |
| `D_NO_CARDS` | 8 | 0.2500 | 0.7500 | 0.0000 | 1.0000 | 0.6667 | N/A | N/A | 1.0000 | 1.0000 | 0/0 | N/A |
| `D` | 8 | 0.6250 | 0.3750 | 0.0000 | 0.8889 | 0.8889 | 1.0000 | 0.5000 | 1.0000 | 1.0000 | 0/0 | N/A |
