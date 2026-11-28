# ScamGraph V5 — Consumer UX Redesign Specification (`M2.1`: `V5_UX_REDESIGN_SPEC.md`)

Ngày lập: `2026-11-28`  
Milestone: **`M2.1 — Consumer UX Redesign`** (Frontend-only UX & State Architecture Redesign; giữ nguyên 100% Backend V4/M2, API contracts, prompt AI, ngưỡng RAG và benchmark M1.4)

---

## 1. Tóm tắt Audit Thực tế M2 trước Thiết kế lại

1. **Vấn đề trải nghiệm (đã xác minh trên `docs/screenshots/` & source React):**
   - Toàn bộ trang bị kéo dài quá mức (`390×3199 px` trên mobile, `1280×2338 px` trên Live Gemini desktop) do form nhập và toàn bộ card kết quả kỹ thuật xếp dọc chung một trang.
   - `App.tsx` dùng chung `AppLayout.tsx` (sticky header nhiều tầng chứa `WS-xxxx · Gen N`, `AI: Live Provider`, nút chuyển vai trò, điều hướng tác nghiệp) và `operateTheme` (`#1D4ED8`, bo góc `6–8px`, viền `#CBD5E1`) cho cả người dùng phổ thông lẫn chuyên viên.
   - Người dùng phổ thông bị phơi bày thuật ngữ kỹ thuật không phù hợp: `Pattern Card`, `workspace`, `Hard Negative`, `refund_lure`, `advance_fee`, `account`, `domain`, `sender_real_identity`.
   - Khuyến nghị hành động bị đẩy xuống cuối trang sau khung văn bản nguồn và đối chiếu tri thức, đồng thời còn lặp ý giữa khuyến nghị tĩnh và `advice` từ AI.
2. **5 vấn đề quản lý trạng thái đã xác minh trong `ProtectPage.tsx`:**
   - Sửa văn bản (`handleTextChange`) hoặc chọn tình huống mẫu khác (`handleSelectScenario`) không xóa kết quả phân tích cũ ngay lập tức.
   - `resultSectionRef` khai báo nhưng chưa thực hiện `scrollIntoView()` và chuyển focus tới tiêu đề kết quả cho screen reader / bàn phím.
   - Khi `sessionVersion` thay đổi (reset workspace / hết hạn / đổi vai trò), nội dung nhập và danh sách lịch sử cũ chưa được làm sạch đồng bộ ngay.
   - Lỗi xử lý lịch sử đặt ở cuối trang dài thay vì điểm truy cập gọn trên header.
   - Chưa có trạng thái chờ chuyên biệt mang thông điệp an toàn rõ ràng (chỉ dùng skeleton).

---

## 2. Kiến trúc Hai Trải nghiệm trên Cùng Một Nền tảng

| Trục kiến trúc | **ScamGraph Protect** (Consumer) | **ScamGraph Workspace** (Analyst / V4 Operational) |
|---|---|---|
| **Route** | `/protect` (mặc định `/` khi `Features:ProtectEnabled=true`) | `/report`, `/investigation`, `/patterns` |
| **Layout & Theme** | `ProtectLayout.tsx` + `protectTheme.ts` (`#6D28D9` tím fintech) | `AppLayout.tsx` + `operateTheme` (`#1D4ED8`, giữ nguyên 100% V4) |
| **Chủ đích thiết kế** | Mobile-first, trả lời *"Có nên chuyển tiền không? Làm gì ngay? Vì sao?"*, tải nhận thức thấp | Desktop-first, nhiều dữ liệu đối chứng, Evidence Graph, vòng đời Pattern Card |
| **Truy cập chéo** | Menu **Demo** (`ProtectDemoMenu.tsx`) → nút **`"Không gian chuyên viên (Demo)"`** dùng `switchRole('analyst')` rồi điều hướng sang `/investigation` | Link **`"Kiểm tra trước giao dịch"`** trên `AppLayout` |
| **Backend dùng chung** | Không thay đổi endpoint `/api/v1/*`, CSRF, cookie `sg_session`, DB PostgreSQL, Reporter DTO privacy | Giữ nguyên 100% API, RBAC và migration hiện tại |

---

## 3. Hệ thống Thiết kế (`Protect Design Tokens`)

- **Bảng màu nhận diện riêng (`ScamGraph Protect`):**
  - Primary: `#6D28D9` · Primary Dark: `#4C1D95` · Soft Purple Surface: `#F5F3FF`
  - Background: `#F8F9FC` · Surface: `#FFFFFF` · Border: `#E5E7EB`
  - Text Primary: `#0F172A` · Text Secondary: `#64748B`
  - Semantic Outcomes: Danger `#DC2626` (`suspicious`), Warning `#D97706` (`insufficient_information` / `failed`), Neutral Information `#2563EB` (`no_clear_indicators` — **tuyệt đối không dùng màu xanh lá "An toàn"**).
- **Hình thái & Trợ năng:** Font `Be Vietnam Pro`, bo góc card `16–20px`, grid `8px`, bóng đổ nhẹ, chữ nội dung tối thiểu `16px`, vùng chạm `>= 44px`, `:focus-visible` tương phản cao, hỗ trợ `prefers-reduced-motion`.

---

## 4. Hành trình Người dùng 3 Trạng thái (`Input` → `Analyzing` → `Result`)

### 4.1. Trước & Sau Thiết kế lại
- **Trước (M2):** Header nghiệp vụ sticky nhiều dòng → Form nhập + nút mẫu → 4 card kết quả xếp nối dài bên dưới form → Lịch sử ở đáy trang.
- **Sau (M2.1):**
  - Header tối giản (`58–64px`): Logo + wordmark `ScamGraph Protect` (kèm huy hiệu `Demo`) · Nút `Lịch sử` (mở Drawer) · Nút `Menu Demo`.
  - **Trạng thái A (`Input`):** Tiêu đề *"An tâm trước mỗi giao dịch."*, ô nhập chính + đếm ký tự (`4.000`) + xác nhận dữ liệu giả lập/ẩn danh mặc định chưa tích + CTA *"Kiểm tra với AI"* + 3 tình huống mẫu dễ hiểu (*Yêu cầu nộp phí hoàn tiền*, *Người thân nhờ chuyển tiền gấp*, *Thông báo từ ngân hàng*). Không có card kết quả trống.
  - **Trạng thái B (`Analyzing`):** Thay thế form nhập bằng màn hình chờ tối giản với thanh tiến trình vô định (không `%` giả): *"AI đang kiểm tra nội dung"* + nhắc nhở *"Trong lúc này, bạn chưa nên thực hiện giao dịch."* + nút *Hủy kiểm tra*.
  - **Trạng thái C (`Result`):** Thay thế form nhập (trừ nút quay lại *Chỉnh sửa tin nhắn* / *Kiểm tra nội dung khác*) và tự động cuộn + focus vào vùng kết quả theo thứ tự ưu tiên:
    1. **Trạng thái rủi ro & giải thích ngắn** (4 mẫu: *Khoan chuyển tiền!* / *Cần kiểm tra thêm* / *Chưa thấy dấu hiệu rõ ràng* + cảnh báo *"Kết quả này không đảm bảo giao dịch an toàn."* / *Chưa thể kiểm tra*).
    2. **Bạn nên làm gì ngay?** (2–3 hành động ưu tiên cao nhất, khử trùng lặp, mở rộng được).
    3. **Vì sao AI cảnh báo / đưa ra nhận định này?** (Trích dẫn nguyên văn + nhãn tiếng Việt dễ hiểu, không lộ enum thô).
    4. **Thủ đoạn tương tự** (chỉ hiện thành thẻ chính khi có tri thức khớp đã duyệt — hoặc ghi nhận rõ nếu tri thức đã bị thu hồi; `PAT-xxx · vN` ẩn vào phần chi tiết mở rộng).
    5. **Xem chi tiết phân tích** (Accordion mặc định đóng: tóm tắt đầy đủ, văn bản đã che thông tin nhạy cảm, đối chiếu điều kiện loại trừ, điểm còn thiếu đã Việt hóa, nguồn gốc tri thức, giới hạn AI).

---

## 5. Bản đồ Thành phần (`src/features/protect/` & `src/pages/`)

- `protectTheme.ts`: Theme tím Fintech + `ProtectShieldIllustration` SVG gọn nhẹ.
- `protectUtils.ts`: State types, scenarios không jargon, localized `kind`/`unknowns`/`exclusionConditions`, deduplicated safety actions, strict `toSafeProtectResult` projection, Vietnamese error mapper.
- `ProtectLayout.tsx`, `ProtectHeader.tsx`, `ProtectDemoMenu.tsx`, `ProtectHistoryDrawer.tsx`, `ProtectFooter.tsx`.
- `ScamInput.tsx`, `ProtectAnalyzingView.tsx`, `RiskResult.tsx`, `SafetyActionList.tsx`, `EvidenceHighlights.tsx`, `KnowledgeMatch.tsx`, `ProtectDetailsAccordion.tsx`.
- `ProtectPage.tsx`: State machine 3 pha (`input | analyzing | result`) + `requestSeqRef` + `AbortController` + làm sạch toàn bộ state khi sửa input / chọn mẫu / đổi session hoặc reset.

---

## 6. Kiểm thử Đáp ứng & Bộ Tiêu chí Nghiệm thu M2.1 (`14/14` mục)
- Breakpoints bắt buộc: `320×568`, `360×800`, `390×844`, `768×1024`, `1024×768`, `1440×900` (`0` cuộn ngang, `0` cắt chữ, header mobile không che nội dung).
- Đủ 14 mục checklist M2.1: nhận diện riêng, header mobile gọn, CTA *"Kiểm tra với AI"*, màn hình chờ rõ ràng, kết quả thay thế form ngay khi xong, hành động an toàn ưu tiên trước chi tiết kỹ thuật, không còn enum tiếng Anh thô, sửa/kiểm tra lại dễ dàng, lịch sử trên header, sửa input là xóa kết quả cũ ngay, chuyển sang chuyên viên hoạt động chuẩn, mobile `320–390px` sạch, ảnh chụp 4 trạng thái + màn hình chính/lịch sử/menu, và regression + Live Gemini đều pass.
