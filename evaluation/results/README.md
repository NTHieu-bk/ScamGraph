# Evaluation Results (`evaluation/results`)

This directory stores **only actual execution outputs** produced by `ScamGraph.EvalRunner`. Historical runs (such as `run-20261127-162040-a-test`) are preserved immutably per `AUDIT_AND_FIX.md` §1 & §6. **No fabricated or mock scores are ever labeled as live AI benchmarks.**

## Commands

1. **Live Provider Smoke (`FIX-01` / `R03`, max 5 bounded calls — requires `AI__ApiKey`):**
   ```powershell
   $env:AI__ApiKey = "<YOUR_OPENAI_API_KEY>"
   dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --live-smoke
   ```

2. **Offline Rule Baseline A (`v1` 100-item set or `v2` hard challenge set — no LLM required):**
   ```powershell
   dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --dataset v1 --baseline A --split test
   dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --dataset v2 --baseline A --split test
   ```

3. **Validation Tuning & Full Live Baselines (`A`, `B`, `C`, `D_NO_CARDS`, `D` — requires `AI__ApiKey`):**
   ```powershell
   # Step 1: Run on validation split ONLY to verify/freeze threshold
   dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --dataset v1 --baseline ALL --split validation

   # Step 2: Freeze config, then run once on held-out test split
   dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --dataset v1 --baseline ALL --split test
   dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --dataset v2 --baseline ALL --split test
   ```

4. **Optional Offline Pipeline Parity Smoke (`mock_smoke` — labeled `-MOCK-SMOKE` in folder & manifest, NEVER treated as live AI benchmark):**
   ```powershell
   dotnet run --project evaluation/runner/ScamGraph.EvalRunner.csproj -- --dataset v2 --baseline ALL --split validation --ai-mode mock_smoke
   ```

> **Cost Accounting Note:** `EstimatedCostPerReportUsd` is reported as `"N/A"` unless verified provider pricing rates (per 1M tokens) are explicitly supplied via `EVAL_PRICE_INPUT_PER_1M`, `EVAL_PRICE_OUTPUT_PER_1M`, and `EVAL_PRICE_EMBED_PER_1M`.
