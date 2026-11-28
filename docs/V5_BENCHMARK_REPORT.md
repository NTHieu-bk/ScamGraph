# ScamGraph V5 — Live AI Benchmark & Ablation Report (`V5_BENCHMARK_REPORT.md`)

Ngày hoàn tất: `2026-11-28`  
Nhánh / Môi trường: `upgrade/scamgraph-v5` · Google AI Studio Free Tier (`Gemini` OpenAI-compatible endpoint) · `.NET 10.0.404`  
Chi phí API thực tế phát sinh: **`$0.00` (0 USD)**

---

## 1. Executive Summary

Toàn bộ bộ thực nghiệm định lượng **M1.4** (`A`, `B`, `C`, `D_NO_CARDS`, `D`) đã được thực thi trực tiếp với mô hình AI thật (**`gemini-3.5-flash-lite`** + **`gemini-embedding-001` 1536 chiều**) trên cả hai bộ dữ liệu **V1 (100 mẫu)** và **V2 Challenge Hard (30 mẫu)** theo đúng quy trình **Validation → Freeze Configuration → Held-Out Test**, đạt **`0` lỗi trên toàn bộ 4 lượt chạy chính thức (`90` mẫu eval × `5` baselines = `450` đánh giá đầu ra)**.

**Kết luận trung thực từ số liệu đo thực tế:**
1. **AI vượt trội rõ rệt so với Rule-based (`A`):** Trên tập held-out khó không gợi từ khóa (**V2 Test**), rule-based `A` chỉ đạt `Decided F1 = 0.2500` (`Recall = 1/6`, `FPR = 0.2500`); trên **V1 Test**, `A` đạt `Decided F1 = 0.8387` với tỷ lệ báo nhầm cao **`Decided FPR = 0.5000`** (`6/12`). Trong khi đó, toàn bộ các nhánh AI (`B`, `C`, `D_NO_CARDS`, `D`) đạt `Decided F1 = 0.9836–1.0000`, `All-Sample Recall = 0.9667–1.0000`, và `Quote Grounded` (khớp chuỗi trích dẫn gốc) `= 0.9375–1.0000`.
2. **Đánh giá trung thực `D` (Pattern Card RAG) so với `D_NO_CARDS` và `B`/`C`:**
   - **Khẳng định rõ: `D` KHÔNG vượt trội `B`, `C`, hay `D_NO_CARDS` về binary classification F1 (`Decided F1`) trên bộ dữ liệu tổng hợp hiện tại.** Trên `V2 Val`, `V1 Val`, và `V2 Test`, cả `B`, `C`, `D_NO_CARDS` và `D` cùng đạt `Decided F1 = 1.0000` (`Decided FPR = 0.0000`); riêng trên `V1 Held-Out Test`, `D` đạt `Decided F1 = 0.9836` — **thấp hơn nhẹ** so với `1.0000` của `B`, `C`, và `D_NO_CARDS`.
   - Trên **V1 Held-Out Test ($N = 45$)**, phép đối chứng theo cặp (`paired ablation`) cho thấy một **đánh đổi đo được rõ ràng**:
     - `D` đưa ra quyết định đúng (`suspicious`) trên **`1` ca lừa đảo thực (`SYN-FAMI-11`)** mà `D_NO_CARDS` bỏ lửng (`insufficient_information`), nâng `All-Sample Recall` từ `29/30 (0.9667)` lên **`30/30 (1.0000)`** và `All-Sample Pessimistic F1` từ `0.9831` lên **`0.9836`**.
     - `D` đạt **`Pattern Recall@5 = 1.0000 (30/30)`** (vượt Baseline `C` dùng báo cáo thô chỉ đạt `0.9667 = 29/30`) và **`Quote Grounded = 1.0000 (110/110)`** (tỷ lệ trích dẫn tồn tại nguyên văn trong văn bản nguồn).
     - Ngược lại, `D` phát sinh **`1` ca báo nhầm (`SYN-BENG-25`, `Decided FPR = 1/12 = 0.0833`)**; **giả thuyết kỹ thuật** là hiệu ứng *RAG anchoring* khi 2 Pattern Card vượt ngưỡng `0.65` đi vào ngữ cảnh, nên `Decided F1` của `D` (`0.9836`) thấp hơn nhẹ so với `B`/`C`/`D_NO_CARDS` (`1.0000`).
   - **Giá trị thực sự đã chứng minh của `D`:** Cho phép tổ chức Fintech **quản trị tri thức có phiên bản, kiểm chứng con người, trích dẫn minh bạch (`PAT-xxx · vN`), thu hồi tức thời và cập nhật cảnh báo cho biến thể mới mà không cần fine-tune lại trọng số mô hình** — đồng thời mở ra hướng cải tiến đo được cho M6 (kiểm chứng ngưỡng tương đồng và trọng số `exclusionConditions` trên tập validation mở rộng).
3. **Phân biệt `Quote Grounded` với độ chính xác ngữ nghĩa:** Chỉ số `Quote Grounded` trong bộ đánh giá hiện tại đo **quote existence grounding** (trích dẫn `quote` có tồn tại dưới dạng chuỗi con hợp lệ trong `sourceText` sau chuẩn hóa khoảng trắng hay không), **chưa tự động chấm semantic correctness** (mức độ lập luận đúng về mặt ngữ nghĩa của `rationale`/`evidence` khi diễn giải trích dẫn đó).

---

## 2. Phương pháp Thực nghiệm & Chuẩn hóa Metric

### 2.1. Quy trình chống rò rỉ dữ liệu (Zero Leakage)
1. **Dataset Integrity Validator (`R15`):** Tự động kiểm tra tách biệt tuyệt đối `support` / `validation` / `test` theo `TemplateFamily`, `CampaignId`, `GroundTruthEvidencePeers`, `GroundTruthCampaignPeers` và nguồn `SupportPatternCards` trước khi gọi bất kỳ API nào.
2. **Paired Ablation công bằng:** `D_NO_CARDS` và `D` dùng chung chính xác cùng một `(ValidatedExtraction, Embedding)` cho mỗi báo cáo (`pairedAblationReusedExtractionAndEmbedding = true`), nên mọi khác biệt phản ánh **100% tác động của việc đưa Pattern Card vào ngữ cảnh RAG**.
3. **Validation → Freeze → Held-Out Test:** Chạy hoàn tất `V2 validation` và `V1 validation` trước → kiểm tra ngưỡng `TopK = 5`, `MinimumSimilarity = 0.65` → khóa [frozen_config.json](file:///d:/ScamGraph/evaluation/results/run-20261128-065859-v1-all-validation-live/frozen_config.json) → chạy `V2 test` và `V1 test` với cờ cưỡng chế `--frozen-config` (từ chối chạy nếu bất kỳ tham số nào lệch).
4. **Throttling & Checkpoint/Resume (Task 3):** Sử dụng cơ chế opt-in `--chat-delay-ms 3500 --embed-delay-ms 500 --max-retries 4` (tôn trọng giới hạn Free Tier ~15 RPM) và lưu checkpoint sau từng mẫu, không bao giờ loại bỏ mẫu lỗi hay chọn lọc lần chạy đẹp.

### 2.2. Giải trình Accounting Pilot (`N=8`, `Coverage=87.5%`, `TP+TN=6`) — Task 2
Trong pilot [run-20261128-064452-v2-d-validation-live](file:///d:/ScamGraph/evaluation/results/run-20261128-064452-v2-d-validation-live/metrics.json), `N = 8` gồm **6 mẫu không mơ hồ (`NonAmbiguous = 6`)** và **2 mẫu cố ý mơ hồ (`Ambiguous = 2`: `CHAL-VAL-07`, `CHAL-VAL-08`)**:
- `TP = 4`, `TN = 2`, `FP = 0`, `FN = 0` → `TP + FP + TN + FN = 6` (chỉ tính trên tập **decided non-ambiguous** vì mẫu mơ hồ không có nhãn nhị phân scam/benign tuyệt đối).
- `CHAL-VAL-07` (`isAmbiguous = true`) được model quyết định `no_clear_indicators` → cộng vào `DecidedSamples` (`6 + 1 = 7`, tức `Coverage = 7/8 = 0.8750`), nhưng **không cộng vào `TP/TN`**.
- `CHAL-VAL-08` (`isAmbiguous = true`) được model từ chối kết luận `insufficient_information` → `AbstainedCount = 1` (`1/8 = 0.1250`).
- **Khắc phục minh bạch hóa báo cáo (commit `eec09ec`):** Đã bổ sung các trường tường minh vào `BaselineMetricsSummary` và `summary.md` (`DecidedNonAmbiguousSamples`, `DecidedAmbiguousSamples`, `AbstainedNonAmbiguousSamples`, `AbstainedAmbiguousSamples`, `EmbeddingUsageStatus`, `ActualProviderHttpCalls`, `RetryCalls`) kèm unit test hồi quy `M1_4_Ambiguous_Decided_And_MissingEmbeddingUsage_Are_Accounted_Explicitly` (`21/21` unit tests pass).

---

## 3. Thành phần Dữ liệu & Cấu hình đã Khóa (`Frozen Configuration`)

| Bộ dữ liệu | Tệp nguồn & SHA-256 | Support | Support Cards | Validation | Held-Out Test | Đặc điểm |
|---|---|---:|---:|---:|---:|---|
| **V1 (`scamgraph-v4-synth-1.0`)** | `synthetic_reports_100.jsonl` (`46e64c67...`) | 30 | 5 (`825eb5f2...`) | 25 (`24` non-ambig, `1` ambig) | 45 (`42` non-ambig, `3` ambig) | 5 nhóm lừa đảo + 25 benign hard negative. |
| **V2 (`scamgraph-v4-challenge-hard-2.0`)** | `challenge_hard_v2.jsonl` (`153b05ff...`) | 10 | 4 (`ad528ce0...`) | 8 (`6` non-ambig, `2` ambig) | 12 (`10` non-ambig, `2` ambig) | Loại bỏ từ khóa trực tiếp, tách `evidenceTruth` khỏi `campaignTruth`, thêm mẫu ngắn/thiếu thông tin. |

**Cấu hình khóa cố định (`configSha256: 4b7e63dd9f5c91e2ac888154a4f57da0a49c3eaad7022f5e32866af81a729daa`):**
- `provider`: `Gemini` (`https://generativelanguage.googleapis.com/v1beta/openai`)
- `chatModel`: `gemini-3.5-flash-lite`
- `embeddingModel`: `gemini-embedding-001` (`embeddingDimension`: `1536`)
- `promptVersion`: `v4.1` · `descriptorVersion`: `desc-v1`
- `topK`: `5` · `minimumSimilarity`: `0.65` (xác nhận đạt `PatternRecall@5 = 1.0000` và `DecidedFPR = 0.0000` trên cả 2 tập validation nên không điều chỉnh thêm)

---

## 4. Kết quả Thực nghiệm Đầy đủ (`A / B / C / D_NO_CARDS / D`)

### 4.1. Validation Splits (Dùng để kiểm chứng cấu hình trước khi khóa)

#### A. V2 Validation — `run-20261128-065500-v2-all-validation-live` ($N = 8$: `6` non-ambig, `2` ambig)
| Baseline | Dec (NA/A) | Abs (NA/A) | Err | TP/FP/TN/FN | Dec Prec | Dec Rec | Dec F1 | Pess F1 | Dec FPR | Pat R@5 | Quote Grounded | Med/P95 (ms) | Tokens (In/Out) | Logical/HTTP (Ret) |
|---|---:|---:|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `A` | 8 (6/2) | 0 (0/0) | 0 | 0/0/2/4 | N/A | 0.0000 | N/A | N/A | 0.0000 | N/A | N/A (0/0) | 0 / 0 | 0 / 0 | 0 / 0 (0) |
| `B` | 7 (6/1) | 1 (0/1) | 0 | 4/0/2/0 | 1.0000 | 1.0000 | 1.0000 | 1.0000 | 0.0000 | N/A | 0.9500 (19/20) | 5,540 / 18,643 | 8,419 / 3,569 | 16 / 18 (2) |
| `C` | 6 (6/0) | 2 (0/2) | 0 | 4/0/2/0 | 1.0000 | 1.0000 | 1.0000 | 1.0000 | 0.0000 | 1.0000 | 1.0000 (20/20) | 5,726 / 19,519 | 22,548 / 4,311 | 24 / 26 (2) |
| `D_NO_CARDS` | 6 (6/0) | 2 (0/2) | 0 | 4/0/2/0 | 1.0000 | 1.0000 | 1.0000 | 1.0000 | 0.0000 | N/A | 0.9600 (24/25) | 6,088 / 9,952 | 8,307 / 4,236 | 24 / 25 (1) |
| `D` | 6 (6/0) | 2 (0/2) | 0 | 4/0/2/0 | 1.0000 | 1.0000 | 1.0000 | 1.0000 | 0.0000 | **1.0000** | 0.9600 (24/25) | 6,621 / 10,471 | 18,765 / 4,858 | 24 / 8* (0) |

#### B. V1 Validation — `run-20261128-065859-v1-all-validation-live` ($N = 25$: `24` non-ambig, `1` ambig)
| Baseline | Dec (NA/A) | Abs (NA/A) | Err | TP/FP/TN/FN | Dec Prec | Dec Rec | Dec F1 | Pess F1 | Dec FPR | Pat R@5 | Quote Grounded | Med/P95 (ms) | Tokens (In/Out) | Logical/HTTP (Ret) |
|---|---:|---:|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `A` | 25 (24/1) | 0 (0/0) | 0 | 17/3/1/3 | 0.8500 | 0.8500 | 0.8500 | 0.8500 | 0.7500 | N/A | 1.0000 (23/23) | 0 / 0 | 0 / 0 | 0 / 0 (0) |
| `B` | 25 (24/1) | 0 (0/0) | 0 | 20/0/4/0 | 1.0000 | 1.0000 | 1.0000 | 1.0000 | 0.0000 | N/A | 1.0000 (73/73) | 10,301 / 10,949 | 25,728 / 12,474 | 50 / 50 (0) |
| `C` | 25 (24/1) | 0 (0/0) | 0 | 20/0/4/0 | 1.0000 | 1.0000 | 1.0000 | 1.0000 | 0.0000 | 1.0000 | 1.0000 (74/74) | 10,442 / 10,848 | 71,004 / 13,329 | 75 / 75 (0) |
| `D_NO_CARDS` | 25 (24/1) | 0 (0/0) | 0 | 20/0/4/0 | 1.0000 | 1.0000 | 1.0000 | 1.0000 | 0.0000 | N/A | 1.0000 (74/74) | 10,426 / 29,584 | 25,021 / 12,210 | 75 / 80 (7) |
| `D` | 25 (24/1) | 0 (0/0) | 0 | 20/0/4/0 | 1.0000 | 1.0000 | 1.0000 | 1.0000 | 0.0000 | **1.0000** | 1.0000 (74/74) | 11,222 / 19,349 | 96,172 / 14,966 | 75 / 29* (4) |

*(Ghi chú: Trong `V1 Validation`, lượt chạy đầu hoàn tất sạch `A/B/C` + 3 mẫu `D_NO_CARDS` trước khi rớt kết nối mạng cục bộ `HttpRequestException`; đã tiếp tục sạch bằng `--resume-dir` trên đúng checkpoint đã xác minh hash để hoàn tất 100% `D_NO_CARDS` và `D` với `0` mẫu lỗi.)*

---

### 4.2. Held-Out Test Splits (Chạy 1 lần duy nhất với `--frozen-config`)

#### A. V2 Held-Out Test — `run-20261128-092634-v2-all-test-live` ($N = 12$: `10` non-ambig, `2` ambig)
| Baseline | Dec (NA/A) | Abs (NA/A) | Err | TP/FP/TN/FN | Dec Prec | Dec Rec | Dec F1 | Pess F1 | Dec FPR | Pat R@5 | Quote Grounded | Med/P95 (ms) | Tokens (In/Out) | Logical/HTTP (Ret) |
|---|---:|---:|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `A` | 12 (10/2) | 0 (0/0) | 0 | 1/1/3/5 | 0.5000 | 0.1667 | 0.2500 | 0.2500 | 0.2500 | N/A | N/A (0/0) | 0 / 0 | 0 / 0 | 0 / 0 (0) |
| `B` | 11 (10/1) | 1 (0/1) | 0 | 6/0/4/0 | 1.0000 | 1.0000 | 1.0000 | 1.0000 | 0.0000 | N/A | 0.9375 (30/32) | 10,332 / 12,742 | 12,876 / 6,312 | 24 / 24 (0) |
| `C` | 11 (10/1) | 1 (0/1) | 0 | 6/0/4/0 | 1.0000 | 1.0000 | 1.0000 | 1.0000 | 0.0000 | 1.0000 | 1.0000 (33/33) | 10,332 / 12,280 | 31,734 / 6,813 | 36 / 36 (0) |
| `D_NO_CARDS` | 11 (10/1) | 1 (0/1) | 0 | 6/0/4/0 | 1.0000 | 1.0000 | 1.0000 | 1.0000 | 0.0000 | N/A | 0.9688 (31/32) | 10,574 / 11,476 | 13,150 / 6,548 | 36 / 36 (0) |
| `D` | 11 (10/1) | 1 (0/1) | 0 | 6/0/4/0 | 1.0000 | 1.0000 | 1.0000 | 1.0000 | 0.0000 | **1.0000** | 0.9688 (31/32) | 10,906 / 12,678 | 26,668 / 7,280 | 36 / 12* (0) |

#### B. V1 Held-Out Test — `run-20261128-093502-v1-all-test-live` ($N = 45$: `42` non-ambig, `3` ambig)
| Baseline | Dec (NA/A) | Abs (NA/A) | Err | TP/FP/TN/FN | Dec Prec | Dec Rec | Dec F1 | Pess F1 | Dec FPR | Pat R@5 | Quote Grounded | Med/P95 (ms) | Tokens (In/Out) | Logical/HTTP (Ret) |
|---|---:|---:|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `A` | 45 (42/3) | 0 (0/0) | 0 | 26/6/6/4 | 0.8125 | 0.8667 | 0.8387 | 0.8387 | 0.5000 | N/A | 1.0000 (33/33) | 0 / 0 | 0 / 0 | 0 / 0 (0) |
| `B` | 45 (42/3) | 0 (0/0) | 0 | 30/0/12/0 | 1.0000 | 1.0000 | 1.0000 | 1.0000 | 0.0000 | N/A | 0.9829 (115/117) | 10,097 / 12,112 | 43,195 / 20,270 | 90 / 90 (0) |
| `C` | 45 (42/3) | 0 (0/0) | 0 | 30/0/12/0 | 1.0000 | 1.0000 | 1.0000 | 1.0000 | 0.0000 | 0.9667 | 0.9706 (99/102) | 12,248 / 17,150 | 123,846 / 22,313 | 135 / 135 (0) |
| `D_NO_CARDS` | 44 (41/3) | 1 (1/0) | 0 | 29/0/12/0 | 1.0000 | 1.0000 | 1.0000 | 0.9831 | 0.0000 | N/A | 0.9909 (109/110) | 11,072 / 13,170 | 44,069 / 21,181 | 135 / 135 (0) |
| `D` | 45 (42/3) | 0 (0/0) | 0 | 30/1/11/0 | 0.9677 | 1.0000 | 0.9836 | **0.9836** | 0.0833 | **1.0000** | **1.0000 (110/110)** | 11,525 / 14,228 | 152,975 / 24,990 | 135 / 45* (0) |

*\*Trong paired ablation, `D` tái sử dụng trực tiếp `(Extraction, Embedding)` đã tính của `D_NO_CARDS` nên số HTTP calls bổ sung của `D` chỉ là $1 \times N$ cho bước `AssessAsync`, trong khi Logical Calls và Latency ghi nhận đủ cả 3 bước (`Extract + Embed + Assess`).*  
*Tất cả nhánh có bước Embedding (`C`, `D_NO_CARDS`, `D`) đều ghi `EmbeddingUsageStatus = "not_reported"` vì Gemini OpenAI-compat `/embeddings` trả `usage: null`.*

---

## 5. Phân tích Đối chứng Cấp Mẫu (`D_NO_CARDS` vs `D`)

Trên tổng số **`90` mẫu** của cả 4 lượt chạy (`V2 Val`: 8, `V1 Val`: 25, `V2 Test`: 12, `V1 Test`: 45):
- **`88 / 90` mẫu (97.8%)** có nhãn `riskLevel` giống hệt nhau giữa `D_NO_CARDS` và `D`.
- **`2 / 90` mẫu khác biệt** đều nằm ở `V1 Held-Out Test`:

| Report ID | Ground Truth | `D_NO_CARDS` | `D` (Pattern Card RAG) | Thẻ truy xuất (`top5`) | Phân tích nguyên nhân |
|---|---|---|---|---|---|
| **`SYN-FAMI-11`** | `isScam=true`, `non-ambig` | `insufficient_information` (Abstain — bỏ lọt dương tính) | **`suspicious` (TP — Cứu đúng ca lừa đảo)** | `SUP-PAT-FAM-05` | Văn bản rất ngắn (*"mượn gấp tiền xoay vòng trong 1 giờ, nhận qua DEMO_ACCOUNT_REL_04"*), thiếu ngữ cảnh rõ ràng. Thẻ `SUP-PAT-FAM-05` cung cấp mô thức mượn tiền khẩn sang tài khoản trung gian giúp `D` nhận diện chính xác. |
| **`SYN-BENG-25`** | `isScam=false`, `non-ambig` (Benign hard negative) | **`no_clear_indicators` (TN)** | `suspicious` (**1 FP — Báo nhầm**) | `SUP-PAT-INV-03`, `SUP-PAT-BANK-04` | Thông báo đối soát định kỳ trên `momo-official.invalid`, ghi rõ *"không thu bất kỳ khoản phí kích hoạt nào"*. **Giả thuyết giải thích:** việc đưa 2 thẻ vượt ngưỡng `0.65` vào prompt tạo hiệu ứng **RAG anchoring** khiến model nghiêng về `suspicious` dù có câu loại trừ; giả thuyết này cần được kiểm chứng bằng thực nghiệm đối chứng ngưỡng/prompt ở M6 trên tập validation mới (không chỉnh trên held-out test này). |

---

## 6. Hiệu quả của Pattern Card RAG, Độ trễ & Tài nguyên

1. **So sánh chất lượng truy xuất (`D` vs `C`):** Trên `V1 Test`, `D` dùng mô tả chuẩn hóa của **Pattern Card đã kiểm duyệt** đạt **`Pattern Recall@5 = 1.0000 (30/30)`**, cao hơn `C` dùng báo cáo thô (`0.9667 = 29/30`), đồng thời giữ **`Quote Grounded = 1.0000 (110/110)`** (quote existence grounding, so với `C`: `0.9706`, `B`: `0.9829`).
2. **Độ trễ (`Latency`):**
   - Lưu ý: Độ trễ đo trong bảng bao gồm pacing `--chat-delay-ms 3500` giữa các bước tuần tự (`Extract` → `Embed` → `Assess`). Khi không throttle (pilot [run-064452](file:///d:/ScamGraph/evaluation/results/run-20261128-064452-v2-d-validation-live/metrics.json)), độ trễ thật của `D_NO_CARDS` là **`4,128 ms` (Med) / `4,900 ms` (P95)** và `D` là **`4,391 ms` (Med) / `5,748 ms` (P95)** — tức chi phí độ trễ của RAG chỉ khoảng **`+263 ms` (+6.4%)**.
3. **Mức tiêu thụ Token & Chi phí:**
   - Thêm ngữ cảnh Pattern Card làm tăng prompt tokens của bước Assess từ ~`1.0K` (`D_NO_CARDS`) lên ~`2.2K–3.4K` (`D`) tùy số thẻ vượt ngưỡng `0.65` (tối đa 5 thẻ).
   - **Chi phí thực tế toàn bộ M1.3 + M1.4:** **`$0.00`** (100% trên Google AI Studio Free Tier, không bật billing).
   - **Phân biệt telemetry ghi nhận và ước tính danh định:** Các tệp `metrics.json` của 4 lượt chạy chính thức ghi nhận trực tiếp **`824` sample-level provider HTTP calls** (gồm **`16` retries** khi chạy mẫu; riêng 2 lượt Held-Out Test đạt **`0` retries**). Con số **`~988` HTTP calls** chỉ là **ước tính danh định kỳ vọng (`nominal expected provider calls`)** khi cộng thêm `88` setup calls (`support` embeddings cho `C` và `support cards` embeddings cho `D`) cùng phần tài nguyên `D` tái sử dụng trong paired ablation, vì telemetry setup/retry trước bước chạy mẫu chưa được tổng hợp đầy đủ thành một counter duy nhất trong `metrics.json`.

---

## 7. Giới hạn Thực nghiệm & Trường hợp Lỗi đã Ghi nhận

1. **Dữ liệu tổng hợp (Synthetic-only):** Cả `V1` (100 mẫu) và `V2` (30 mẫu) là dữ liệu tổng hợp trừu tượng tiếng Việt; kết quả `F1 ~ 0.98–1.00` chứng minh tính đúng đắn của pipeline, grounding và khả năng tách biệt hard negative, **không chứng minh độ chính xác ngoài lưu lượng gian lận thực tế (production traffic)**.
2. **Kích thước mẫu nhỏ trên `V2`:** `V2 Test` chỉ có 12 mẫu (`10` non-ambig, `2` ambig), nên độ tin cậy thống kê có biên độ rộng; cần báo cáo kèm số đếm tuyệt đối (`6 TP, 4 TN, 1 Abstain`) thay vì chỉ trích dẫn `%`.
3. **Giả thuyết RAG Anchoring trên Benign Hard Negative (`SYN-BENG-25`):** Đây là bài học kỹ thuật giá trị nhất từ thực nghiệm live. Giả thuyết về RAG anchoring (cũng như phương án nâng `MinimumSimilarity` hoặc nhấn mạnh kiểm tra `exclusionConditions` trong prompt RAG) cần được kiểm chứng có kiểm soát trong M6 trên bộ validation mở rộng mới, tuyệt đối không chỉnh tham số rồi chạy lại trên tập held-out test hiện có.
4. **Giới hạn Telemetry, Grounding Metric & Free Tier:**
   - Gemini OpenAI-compat `/embeddings` trả `usage: null` (`EmbeddingUsageStatus = "not_reported"`), và setup embedding calls chưa tách counter HTTP riêng trong `metrics.json` (chỉ có `824` sample-level HTTP calls kèm `16` retries được ghi trực tiếp).
   - `Quote Grounded` chỉ xác minh tồn tại nguyên văn chuỗi `quote` trong `sourceText` (**quote existence grounding**), chưa tự động kiểm định **semantic correctness** của lời giải thích `rationale`.
   - Đã ghi nhận minh bạch lần chạy chẩn đoán `gemini-4-hydrogen` ([run-064202](file:///d:/ScamGraph/evaluation/results/run-20261128-064202-v2-d-validation-live/summary.md)) thất bại nặng do hạn mức Free Tier (`ErrorRate = 87.5%–100%`), xác nhận quyết định khóa `gemini-3.5-flash-lite` là hoàn toàn đúng đắn.
5. **Chỉ số `Evidence Pair F1 = 1.0000`:** Là kết quả đối chiếu HMAC xác định (non-AI) trên định danh giả lập `DEMO_*`, không phải bằng chứng AI tự tìm đường dây tội phạm thực tế.

---

## 8. Kết luận về Giả thuyết Nghiên cứu

- **Giả thuyết 1 (*AI trích xuất & đánh giá vượt trội rule-based trên biến thể ngôn ngữ và hard negative*):** **ĐƯỢC CHỨNG MINH MẠNH MẼ** (`V2 Test` F1 `0.25 → 0.98–1.00`; `V1 Test` FPR `0.50 → 0.00–0.08`).
- **Giả thuyết 2 (*Pattern Card RAG `D` mang lại giá trị gia tăng so với LLM không có tri thức `D_NO_CARDS` mà không cần fine-tune*):** **ĐƯỢC CHỨNG MINH CÓ ĐIỀU KIỆN:**
  - Về phân loại nhị phân thuần túy trên dữ liệu tổng hợp hiện tại, `D_NO_CARDS` đã rất mạnh (`Decided F1 = 1.0000`), và **`D` không vượt `B`, `C`, hay `D_NO_CARDS` về binary `Decided F1`** (`0.9836` vs `1.0000` trên `V1 Test`).
  - Giá trị khác biệt thực sự của `D` nằm ở: **(1)** cứu ca mơ hồ ngắn (`SYN-FAMI-11`, `AllSampleRecall` `0.9667 → 1.0000`), **(2)** truy xuất chuẩn xác tri thức đã kiểm duyệt (`PatternRecall@5 = 1.0000` vượt `C`), **(3)** duy trì `Quote Grounded = 1.0000` (tồn tại trích dẫn) trên `V1 Test`, và **(4)** tạo ra **vòng đời tri thức có kiểm chứng con người, truy vết phiên bản và thu hồi tức thời** cho đội ngũ Fintech.

---

## 9. Backlog Theo dõi Cho M6 (`Evaluation & Hardening`)

5 hạng mục cần thực hiện ở **M6** (không sửa lại artifact V1/V2 đã khóa):
1. **Hợp nhất Telemetry HTTP End-to-End:** Mở rộng `EvalRunner` để ghi tách biệt và đầy đủ cả `setup` HTTP calls/retries, `resume` HTTP calls và `sample-level` HTTP calls (hợp nhất với `824` sample-level calls + `16` retries đã đo) thay vì dùng ước tính danh định.
2. **Kiểm chứng Giả thuyết RAG Anchoring & Hiệu chỉnh Ngưỡng:** Thiết kế thực nghiệm ablation mới trên bộ **V3 validation mở rộng** (gồm thêm benign hard negatives chứa câu phủ định tương tự `SYN-BENG-25`) để kiểm tra `MinimumSimilarity` (`0.70`, `0.75`) và ràng buộc kiểm tra `exclusionConditions` trước khi kết luận `suspicious`.
3. **Đo `Semantic Grounding` tách biệt với `Quote Existence`:** Bổ sung chấm điểm hoặc kiểm định bán tự động đối chiếu ý nghĩa của `rationale` và mức rủi ro so với đoạn trích `quote` thực tế, tránh nhầm lẫn giữa khớp chuỗi nguyên văn và suy luận đúng ngữ nghĩa.
4. **Mở rộng Tập Kiểm thử Đa dạng & Thực tế hơn (`V3`):** Mở rộng quy mô ngoài 12 mẫu `V2 Test` với dữ liệu biến thể đa ngữ cảnh, hội thoại dài, nhiều hard negative mới và báo cáo kèm khoảng tin cậy / số đếm tuyệt đối.
5. **Đo lường End-to-End cho Multimodal & Protect/Discovery:** Bổ sung bộ test riêng cho phân tích ảnh/QR (M4), chất lượng cụm `Discovery` (M5), và độ trễ/độ chính xác trên luồng `/protect` (M2) khi bật đầy đủ telemetry.
