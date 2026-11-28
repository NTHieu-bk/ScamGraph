# Evaluation Dataset Changelog

## v2.0 (`challenge_hard_v2.jsonl` / `manifest_v2.json`) — 2026-11-28 (FIX-03)
- Added independent 30-record hard challenge dataset (`support=10`, `validation=8`, `test=12`) without modifying immutable v1 (`synthetic_reports_100.jsonl`).
- Removed direct label cue phrases from benign/legitimate notices.
- Added short/ambiguous insufficient-information cases (`isAmbiguous: true`).
- Explicitly decoupled `groundTruthEvidencePeers` vs `groundTruthCampaignPeers` (`CHAL-TST-01`/`02` same campaign with rotated accounts; `CHAL-TST-03`/`04` shared escrow account across unrelated incidents).
- Recorded explicit `sourceReportIds` on every support card in `support_pattern_cards_v2.json`.

## v1.0 (`synthetic_reports_100.jsonl` / `manifest.json`) — 2026-11-27
- Initial 100-record synthetic abstract Vietnamese dataset (`support=30`, `validation=25`, `test=45`) frozen prior to audit. Kept immutable for reproducibility.
