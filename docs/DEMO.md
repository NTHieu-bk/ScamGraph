# Kịch bản Demo 3 Phút — ScamGraph V4 (`DEMO.md`)

> Thông điệp chủ đạo: **"Every scam report should make the next scam harder to succeed."**

## Chuẩn bị trước khi bấm máy / thuyết trình
1. Đảm bảo ứng dụng đang chạy ở chế độ `AI__Mode=live` với `AI__ApiKey` hợp lệ. Tuyệt đối **không** dùng kết quả từ chế độ `AI__Mode=mock` để trình bày như đầu ra của mô hình AI thật.
2. Mở trình duyệt ẩn danh mới tại `/report` -> hệ thống tự cấp một `Workspace` demo cô lập mới (`Gen 1`, vai trò `Người báo cáo`). Giải thích ngắn gọn: thanh chuyển vai trò `Người báo cáo / Chuyên viên` là tính năng mô phỏng vai trò phục vụ chấm thi trên dữ liệu giả lập cô lập, không phải xác thực nhân viên nội bộ.
3. Ngoài 4 nút mẫu nhanh bên dưới, giám khảo có thể **tự gõ trực tiếp bất kỳ mô tả tình huống giả lập mới nào** (dùng định danh `DEMO_ACCOUNT_*` / `*.invalid`, không chứa thông tin cá nhân thật hay mã OTP/số thẻ) để kiểm chứng trực tiếp trước và sau khi duyệt thẻ.

## Kịch bản 5 bước (Mục tiêu thời lượng: 2 phút 40 giây)

### Bước 1 — Phát hiện ban đầu khi chưa có tri thức (0:00 – 0:35)
- Tại màn hình **Tiếp nhận báo cáo (`/report`)**, chọn mẫu **1. Kịch bản hoàn tiền #1 (`DEMO_ACCOUNT_REFUND_01`)** và bấm **Gửi & Phân tích báo cáo**.
- Chỉ ra trạng thái: **`Đối chiếu: Chưa có Pattern Card khớp` (`no_match`)**. Gửi tiếp mẫu **2. Kịch bản hoàn tiền #2** (cùng `DEMO_ACCOUNT_REFUND_01`) và một báo cáo tương tự hành vi nhưng khác định danh.

### Bước 2 — Phân tách Tương đồng Hành vi và Bằng chứng Thực thể (0:35 – 1:15)
- Chuyển thanh vai trò trên Header sang **Chuyên viên (Analyst)** -> mở **Không gian điều tra (`/investigation`)**.
- Mở hồ sơ vừa phân tích, trình diễn **2 tab tách biệt hoàn toàn**:
  1. **Tab 1 (Tương đồng hành vi)**: Hiển thị hồ sơ cùng kịch bản nhưng khác tài khoản nhận phí (chỉ tương đồng hành vi, không gán ghép chiến dịch).
  2. **Tab 2 (Bằng chứng thực thể)**: Bật qua lại giữa **Bảng kiểm chứng** và **Đồ thị bằng chứng** -> thấy liên kết `shared_identifier` trên `DEMO_ACCOUNT_REFUND_01` với vị trí ký tự nguồn chính xác. Nhập lý do kiểm toán và bấm **Chấp nhận**.

### Bước 3 — Kiểm chứng & Phát hành Scam Pattern Card (1:15 – 1:55)
- Tích chọn 2 hồ sơ hoàn tiền đã rà soát -> bấm **Tạo Pattern Card nháp**.
- Trên màn hình **Tri thức Pattern Card (`/patterns`)**, chỉnh sửa nhanh **Điều kiện loại trừ** và **Khuyến nghị phòng ngừa**, tích chọn xác nhận kiểm chứng, nhập lý do phê duyệt và bấm **Phê duyệt & Phát hành v1**.
- Nhấn mạnh: *Không huấn luyện lại mô hình; tri thức đã kiểm chứng lập tức được vector hóa có phiên bản.*

### Bước 4 — Phòng ngừa chủ động trên biến thể mới (1:55 – 2:20)
- Chuyển lại vai trò **Người báo cáo** -> quay về `/report`, chọn **3. Biến thể hoàn tiền mới** (giả danh đơn vị vận chuyển, tài khoản hoàn toàn mới `DEMO_ACCOUNT_VARIANT_88`).
- Bấm phân tích -> Hệ thống lập tức hiển thị **`Đối chiếu: Có Pattern Card đã duyệt`** kèm trích dẫn **`PAT-001 · v1`** (chỉ lộ thông tin phòng ngừa công khai, tuyệt đối không lộ báo cáo nguồn của người khác).

### Bước 5 — Kiểm chứng chống báo nhầm (Hard Negative) & Thu hồi (2:20 – 2:45)
- Chọn **4. Thông báo hợp lệ / Hard Negative** (có từ khóa hoàn tiền/giao dịch nhưng nêu rõ không thu phí, không hỏi OTP, tra cứu trên ứng dụng chính thức).
- Kết quả trả về **`Chưa rõ dấu hiệu lừa đảo (Cần đối chiếu kênh chính thức)`** — chứng minh hệ thống xét điều kiện loại trừ thay vì bắt từ khóa mù quáng, đồng thời không bao giờ hứa hẹn “an toàn tuyệt đối”.
