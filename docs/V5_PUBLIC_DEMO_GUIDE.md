# ScamGraph V5 — Hướng dẫn Trải nghiệm Public Demo (`V5_PUBLIC_DEMO_GUIDE.md`)

Ngày cập nhật: `2026-11-29`  
URL Công khai HTTPS: **`https://scamgraph-v5.onrender.com`**  
Hạ tầng miễn phí (`\$0`): **Render Free Web Service** (`1` Docker container, `512 MB` RAM, Singapore) + **Neon Free PostgreSQL 17 (`pgvector`)** + **Google Gemini Free Tier** (`gemini-3.5-flash-lite` + `gemini-embedding-001`, hạn mức dự án AI Studio **`15 RPM` / `250K TPM` / `500 RPD`**).

---

## 1. Quy tắc An toàn & Phạm vi Bản Demo Công khai

- **Chỉ sử dụng dữ liệu tổng hợp / giả lập:** Toàn bộ nội dung kiểm tra nên là tin nhắn mẫu hoặc dữ liệu đã ẩn danh (ví dụ `DEMO_ACCOUNT_*`, `*.invalid`). Tuyệt đối **không nhập mật khẩu, mã OTP, số tài khoản/CCCD thật hay dữ liệu cá nhân thật** (hệ thống tự động chặn HTTP `422` với khóa bí mật/OTP nhạy cảm).
- **Mô phỏng vai trò (Simulated Role Switching):** Tính năng chuyển giữa **Người báo cáo (Reporter)** và **Chuyên viên (Analyst)** trong cùng workspace chỉ phục vụ việc trải nghiệm vòng khép kín *Protect → Discovery → Pattern Card → RAG*, **không phải hệ thống xác thực nhân sự ngân hàng/ví điện tử thật**.
- **Cách ly giữa các người dùng / Ban giám khảo:** Mỗi trình duyệt / phiên ẩn danh tạo một workspace riêng (`WS-...`) lưu trên Neon PostgreSQL trong tối đa `24` giờ (dữ liệu quá hạn sẽ được dọn tự động định kỳ); báo cáo của phiên này hoàn toàn cô lập (`404`) với mọi workspace khác.
- **Lưu ý Cold-Start & Hạn mức Demo Công khai (`\$0`):**
  - Container trên Render Free tự tạm dừng sau `15 phút` không có truy cập; lượt mở đầu tiên có thể mất ~`30–60 giây` (bộ phận trình bày nên truy cập `https://scamgraph-v5.onrender.com/api/v1/health/ready` trước `1–2 phút`).
  - Bảo vệ quota Free Tier: tối đa **`5` workspace/giờ/IP**, **`6` lượt AI/`10 phút`/workspace**, và trần toàn hệ thống **`30` thao tác AI logic/ngày** (`180` HTTP attempts). Riêng mở **`Tổng quan`** (`/workspace`), xem hồ sơ hay bấm **`Quét báo cáo`** (`/discovery`) tiêu tốn **`0` lượt AI**.

---

## 2. Hai Hành trình Trải nghiệm Chính

### Hành trình A — Người dùng cuối (`ScamGraph Protect`: `https://scamgraph-v5.onrender.com/protect`)
1. Chọn một tình huống mẫu nhanh (hoặc dán tin nhắn giả lập), tích chọn xác nhận dữ liệu giả lập, rồi bấm **`Kiểm tra với AI`**.
2. Quan sát kết quả theo 3 nhóm dễ hiểu (`Khoan chuyển tiền!` / `Cần kiểm tra thêm` / `Chưa thấy dấu hiệu rõ ràng`), xem phần **Bạn nên làm gì ngay?**, **Chi tiết đáng chú ý trong nội dung** (trích nguyên văn từ văn bản đã che bớt định danh) và mở mục **Xem chi tiết phân tích** nếu muốn xem đối chiếu tri thức.
3. Mở **Lịch sử** để xem lại các kiểm tra trước trong phiên hiện tại.

### Hành trình B — Chuyên viên Chống Gian lận (`Analyst Workspace`)
1. Mở menu **Demo** → chọn **`Không gian chuyên viên (Demo)`**.
2. Tại **`Tổng quan`** (`/workspace`): Theo dõi KPI báo cáo theo kỳ, hàng đợi công việc tồn đọng, biểu đồ xu hướng theo ngày UTC và bản tin việc cần chú ý (*0 lượt gọi AI*).
3. Để trải nghiệm vòng học tri thức **Discovery → Pattern Card → Protect**:
   - Gửi và phân tích ít nhất `3` báo cáo cùng kiểu hành vi (ví dụ lừa đảo nhiệm vụ/CTV hoặc hoàn tiền khác định danh) tại **`Tiếp nhận báo cáo`** (`/report`).
   - Sang **`Khám phá thủ đoạn mới`** (`/discovery`) → bấm **`Quét báo cáo`** (*0 lượt gọi LLM*) → xem cụm hành vi được nhóm xác định (`complete-link-v1`) → bấm **`Đi tới rà soát`** và tạo bản nháp Pattern Card (hoặc chọn trực tiếp hồ sơ tại **`Không gian điều tra`** `/investigation`).
   - Trên **`Kho tri thức`** (`/patterns`): bản nháp mới luôn ở trạng thái **`draft_only` (chưa tham gia RAG)** cho tới khi chuyên viên kiểm tra điều kiện loại trừ và bấm **`Phê duyệt & Phát hành v1`**.
   - Quay lại **`Kiểm tra trước giao dịch`** (`/protect`) và gửi một biến thể mới chưa từng có trong nguồn: hệ thống sẽ cảnh báo và hiển thị mục **`Thủ đoạn tương tự`** dẫn chiếu Pattern Card vừa duyệt. Nếu bấm **`Thu hồi thẻ`** trên `/patterns`, tri thức ngừng tham gia RAG nhưng lịch sử trích dẫn cũ vẫn bảo toàn trạng thái `revoked`.
