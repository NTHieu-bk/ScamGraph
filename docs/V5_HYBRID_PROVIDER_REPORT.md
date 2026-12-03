# ScamGraph V5 — Báo cáo Kiểm chứng Hybrid AI Provider (`M6 Stage 1` & `Stage 2A`)

Ngày lập: `2026-11-29`  
Nhánh Git: `upgrade/scamgraph-v5` (từ Stage 1 commit `cf44620`, bổ sung Stage 2A redirect/token hardening)  
Phạm vi: Đánh giá kiến trúc **Hybrid AI Provider** trên môi trường local Docker + `EvalRunner` *(bản public Render `https://scamgraph-v5.onrender.com` giữ nguyên Google Gemini Free Tier `gemini-3.5-flash-lite` + `gemini-embedding-001`)*.

---

## 1. Kiến trúc Hybrid & Cô lập Xác thực

| Kênh | Protocol | Endpoint | Model cấu hình | Ghi chú xác minh |
|---|---|---|---|---|
| **Chat** (Extract / Assess / Draft) | `AnthropicMessages` (`x-api-key`, `anthropic-version: 2023-06-01`, `tool_choice`) | `https://1gw.gwai.cloud/v1` | `gemini-3.8-flash` (`AnthropicMaxTokens=4096`) | **`modelIdentityUnverifiedViaGateway = true`** — `gemini-3.8-flash` là alias do gateway trung gian cung cấp, không suy diễn tương đương mô hình chính thức nếu chưa đối chứng độc lập. |
| **Embedding** | OpenAI-compatible `POST /embeddings` (`Authorization: Bearer`) | `https://generativelanguage.googleapis.com/v1beta/openai/` | `gemini-embedding-001` (`EmbeddingDimension=1536`) | Google AI Studio Free Tier chính thức (`100 RPM · 30,000 TPM · 1,000 RPD`, reset theo ngày). |

### Bảo vệ khóa API & Chống chuyển hướng
1. **Tách khóa chéo miền (`EnsureConfiguredForLive`):** `HasDistinctEmbeddingOrigin()` kiểm tra `Scheme/Host/Port` giữa `AI__BaseUrl` và `AI__EmbeddingBaseUrl`. Khi khác miền, hệ thống bắt buộc có `AI__EmbeddingApiKey` riêng và trả `503 AI_CREDENTIAL_MISSING` trước khi gửi bất kỳ request nào (chặn gửi nhầm `AI__ApiKey` sang host khác). Kênh Chat chỉ đọc `_opts.BaseUrl` / `_opts.ApiKey`; kênh Embedding chỉ đọc `ResolveEmbeddingBaseUrl()` / `ResolveEmbeddingApiKey()`.
2. **Tắt HTTP Auto-Redirect (`Stage 2A`):** Cả `AddHttpClient<OpenAiProviderClient>()` trong API (`src/ScamGraph.Api/Program.cs`) lẫn `EvalRunner` đều cấu hình `SocketsHttpHandler { AllowAutoRedirect = false }`. Nếu upstream trả HTTP `301/302/307/308`, `PostJsonWithBoundedRetryAsync` ngắt ngay bằng `503 AI_UPSTREAM_REDIRECT_BLOCKED` mà không tự chuyển tiếp header `x-api-key` hay `Bearer` sang miền đích. Kiểm thử đơn vị xác nhận chỉ `1` request được gửi và target redirect không bao giờ bị gọi.
3. **Tách pacing & phân biệt phạm vi quota:**
   - `QuotaAndConcurrencyGuard` dùng hai hàng đợi độc lập `_chatSpacingSemaphore` và `_embeddingSpacingSemaphore` (`AI__MinChatSpacingMs` vs `AI__MinEmbeddingSpacingMs`, giữ Embedding ở `1,000 ms/req` ≈ `60 RPM < 100 RPM`).
   - Bộ đếm **logical operations** (`global_quota_counters`) lưu bền vững trong PostgreSQL qua container restart; bộ đếm **physical HTTP attempts** (`ProviderAttemptSnapshot`, gồm cả `ChatRetries` và `EmbeddingRetries`) mang tính **cục bộ trong tiến trình (`CounterScopeIsProcessLocal = true`)** và sẽ reset nếu container khởi động lại, nhưng vẫn bị chặn cận trên theo từng lượt logical trong DB.

---

## 2. Xác minh Cơ chế Tính Token của Gateway (`max_tokens = 512` Probe)

Trong Stage 1 `--live-smoke`, một số lượt ghi nhận `completionTokens = 5,238` hoặc `5,484` dù `AnthropicMaxTokens = 4096`. Để tránh suy diễn cách tính phí giống Anthropic chính thức, Stage 2A thực hiện 1 lượt probe trực tiếp tới `https://1gw.gwai.cloud/v1/messages` với **`max_tokens = 512`** (`model = "gemini-3.8-flash"`, `tool_choice` ép `probe_schema`):

```json
{
  "httpStatus": 200,
  "latencyMs": 23112,
  "model": "gemini-3.8-flash",
  "stop_reason": "tool_use",
  "contentBlockTypes": "thinking,tool_use",
  "thinkingCharLengths": "221",
  "usage": {
    "input_tokens": 246,
    "output_tokens": 603,
    "cache_read_input_tokens": 0,
    "output_tokens_details": {
      "thinking_tokens": 432
    },
    "cache_creation_input_tokens": 0
  }
}
```

**Kết luận xác minh:**
- Gateway trả về **hai block** trong `content`: `"thinking"` (bị adapter `OpenAiProviderClient` bỏ qua an toàn trước khi trích JSON) và `"tool_use"`.
- Trường `usage.output_tokens` (`603`) **đã cộng gộp `usage.output_tokens_details.thinking_tokens` (`432`)** cùng phần JSON visible (`603 - 432 = 171` tokens). Do `171 <= 512`, `stop_reason` là `"tool_use"` chứ không cắt `max_tokens`. Điều này giải thích trực tiếp hiện tượng `completionTokens > 4096` ở Stage 1 đồng thời cho thấy **lý do chi phí token/báo cáo cao (~6.7K–7.5K output tokens/báo cáo) và độ trễ ~21–28s/báo cáo đến từ thinking tokens mặc định trên gateway**.
- Phía Google `gemini-embedding-001` qua OpenAI-compat `/embeddings` không trả `usage` (`embeddingUsageStatus = "not_reported"`, không bao giờ diễn giải thành `0` token). Trên ảnh kiểm tra AI Studio thực tế tại Stage 1 (`3 req = 524 tokens`), trung bình khoảng `~175 tokens/request` trên mô tả ngắn.

---

## 3. Tổng hợp Bằng chứng Live Stage 1

### 3.1. `EvalRunner --live-smoke` (6 thao tác Hybrid — [`m6-stage1-hybrid-live-smoke.json`](./evidence/m6-stage1-hybrid-live-smoke.json))

| Thao tác | Model trả về | Latency (ms) | Prompt / Output Tokens | Kết quả |
|---|---|---:|---:|---|
| `extract` | `gemini-3.8-flash` | 7,499 | 1,884 / 2,184 | `4/4` grounded quotes, `0` retry |
| `report_embed` | `gemini-embedding-001` | 725 | `null` (`not_reported`) | `1536` dims, `l2Norm = 0.700135` |
| `assess_no_rag` | `gemini-3.8-flash` | 11,829 | 5,274 / 3,120 | `suspicious`, `4` grounded, `0` cited |
| `pattern_draft` | `gemini-3.8-flash` | 17,384 | 5,250 / 5,484 | `1` sourceRef, `3` exclusionConditions |
| `approval_embed` | `gemini-embedding-001` | 625 | `null` (`not_reported`) | `1536` dims, `l2Norm = 0.698738` |
| `assess_with_rag` | `gemini-3.8-flash` | 9,040 | 13,665 / 5,238 | `suspicious`, `4` grounded, `1` cited card |
| **Tổng** | — | — | **26,073 / 16,026** | **4 Chat + 2 Embed · 0 retry · 0 lỗi** |

### 3.2. Local Docker Hybrid Live E2E (`WS-B57AB3` — [`m6-stage1-local-docker-e2e.sanitized.json`](./evidence/m6-stage1-local-docker-e2e.sanitized.json))
- **Cohort `6` báo cáo:** `3/3` task scam → `suspicious` (`job_related`, che SĐT thô `0901234567`, `100%` grounded quotes), `benign_hard_negative` → `no_clear_indicators`, `insufficient_info` → `insufficient_information`, `delivery_scam_control` → `suspicious` (`impersonation`).
- **Discovery Scan (`0` AI, `265 ms`):** Gom đúng `1` cụm `3/3` task scam (`cohesion = 0.8470`, `meanSimilarity = 0.8683`, `coverageStatus = no_active_cards`), `0/3` báo cáo đối chứng bị gom nhầm.
- **Vòng đời Pattern Card & RAG Exclusion:** Tạo nháp `discovery_candidate` (`activeCards = 0, draftVersions = 1`) → Duyệt `PAT-001 v1` → Biến thể #1 (trước thu hồi) **`matched`** → Thu hồi → Lịch sử vẫn giữ **`cardCurrentStatus = "revoked"`** → Biến thể #2 (sau thu hồi) **`no_match`, `citationsCount = 0`**.
- **Telemetry DB (`n = 8` báo cáo + `1` draft + `1` approval embed = `17` Chat + `9` Embed = `26` HTTP calls):**
  - Độ trễ toàn trình mỗi báo cáo (`extract + embed + assess`): **P50 = `25,446 ms`**, **P95 = `28,421 ms`** (`min = 21,406 ms`, `max = 28,421 ms`).
  - Tổng Chat tokens (`8` báo cáo): **`66,591` prompt** (`TB 8,323.9`/báo cáo) · **`54,111` completion** (`TB 6,763.9`/báo cáo).
  - **Retry = `0` · Structured output failures = `0/8` (`0%`) · Quote grounding = `100%`**.

---

## 4. Khuyến nghị Vận hành (Chặn Stage 2 vs Public Staging)
- **Public Staging (`https://scamgraph-v5.onrender.com`):** **Giữ nguyên Google Gemini chính thức (`gemini-3.5-flash-lite` + `gemini-embedding-001`)**. Lý do: Protect cần độ trễ nhanh (~4–12s trước giao dịch) và nhà cung cấp chính thức ổn định hơn gateway trung gian; độ trễ ~25–28s của `gemini-3.8-flash` (do thinking tokens) phù hợp cho batch benchmark ngoại tuyến ở Stage 2 nhưng sẽ gây chậm UX trực tiếp nếu đưa lên public trước khi tối ưu thinking budget.
- **Stage 2 Evaluation:** Dùng **Hybrid Provider** kèm checkpoint/resume, `1,000 ms` Embedding pacing (`< 100 RPM`), và tái sử dụng cache đã khóa provenance để hoàn tất Discovery và Prevention.
- **Hardening bổ sung trong Stage 2 (`OpenAiProviderClient.cs`, `Program.cs`, `RunnerInfrastructure.cs`):**
  - Vô hiệu hóa HTTP auto-redirect (`AllowAutoRedirect = false`) kèm mã lỗi `503 AI_UPSTREAM_REDIRECT_BLOCKED` trên HTTP `3xx` để chặn rò rỉ header xác thực `x-api-key` / `Bearer`.
  - Bổ sung `.WaitAsync(hardTimeout + 5s)` cho `SendAsync` và `stream.ReadAsync`, kết hợp `SocketsHttpHandler` (`ConnectTimeout = 15s`, `PooledConnectionLifetime = 2m`, `PooledConnectionIdleTimeout = 45s`) và retry `AI_NETWORK_ERROR` cho `HttpRequestException` để xử lý treo SChannel trên Windows.
  - Ghi nhận thực tế: trong Stage 2, gateway `1gw.gwai.cloud` đạt giới hạn quota (`3` lỗi `HTTP 429` liên tiếp) ở phần cuối Prevention Held-Out Test; `EvalRunner` dừng an toàn (`QUOTA_STOP`) và bảo toàn toàn bộ checkpoint (`status: incomplete_quota_exhausted`).
