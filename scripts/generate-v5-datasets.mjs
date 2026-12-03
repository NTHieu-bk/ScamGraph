import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';

/**
 * Deterministic generator for ScamGraph V5 M6 Stage 2 synthetic evaluation datasets:
 *  - evaluation/data/support_pattern_cards_v5.json (6 cards, derived strictly from support split)
 *  - evaluation/data/prevention_v5.jsonl (72 samples: 12 support + 20 validation + 40 test)
 *  - evaluation/data/discovery_v5.jsonl (96 samples: 36 validation + 60 test across 12 families)
 *  - evaluation/data/manifest_v5.json
 *
 * Strictly synthetic Vietnamese data: zero PII, only DEMO_* accounts/contacts and .invalid domains.
 */

const DATA_DIR = path.resolve(process.cwd(), 'evaluation/data');
fs.mkdirSync(DATA_DIR, { recursive: true });

function sha256Lf(text) {
  const normalized = text.replace(/\r\n/g, '\n').replace(/\r/g, '\n');
  return crypto.createHash('sha256').update(normalized, 'utf8').digest('hex');
}

function writeLf(filePath, content) {
  const normalized = content.replace(/\r\n/g, '\n');
  fs.writeFileSync(filePath, normalized, 'utf8');
  return sha256Lf(normalized);
}

// =============================================================================
// 1. SUPPORT PATTERN CARDS V5 (6 cards derived ONLY from the 12 support samples)
// =============================================================================
const supportCards = [
  {
    patternId: 'V5-PAT-JOB-01',
    title: 'Cộng tác viên làm nhiệm vụ chốt đơn ảo ép nộp phí mở khóa',
    suspectedType: 'job_related',
    objective: 'Dẫn dụ người tìm việc làm nhiệm vụ tương tác hoặc đặt đơn ảo hưởng hoa hồng rồi giữ tiền gốc, ép nộp thêm phí kích hoạt/xác minh.',
    behaviorSteps: ['Hứa hoa hồng cao theo nhiệm vụ ngắn', 'Điều hướng sang nhóm chat hoặc cổng nhiệm vụ lạ', 'Báo lỗi rút tiền và yêu cầu chuyển phí trước'],
    indicators: ['Tuyển cộng tác viên nhận thưởng nhanh theo ca', 'Ép chuyển phí kích hoạt hoặc đối ứng để mở khóa ví', 'Tên miền đăng nhập nhiệm vụ không chính thống (.invalid)'],
    exclusionConditions: ['Thông báo tuyển dụng chính thức hoặc lịch phỏng vấn nhân sự không yêu cầu ứng viên nạp tiền hay đặt cọc dưới mọi hình thức.'],
    variants: ['Đánh giá sản phẩm TMĐT', 'Tăng tương tác video nhận hoa hồng', 'Đặt phòng/vé ảo hoàn vốn kèm thưởng'],
    preventionAdvice: ['Không chuyển tiền ký quỹ hay phí kích hoạt cho công việc cộng tác viên trực tuyến.', 'Chỉ ứng tuyển qua website nghề nghiệp chính thức của doanh nghiệp.'],
    derivedFromSplit: 'support',
    sourceReportIds: ['V5-PREV-SUP-01', 'V5-PREV-SUP-02'],
  },
  {
    patternId: 'V5-PAT-REF-02',
    title: 'Thông báo hoàn tiền đơn hàng lỗi kèm điều kiện chuyển phí đối ứng',
    suspectedType: 'refund_related',
    objective: 'Lợi dụng tâm lý chờ nhận tiền hoàn trả do hàng hỏng/giao nhầm để yêu cầu nạn nhân đóng trước phí kích hoạt lệnh hoàn hoặc bấm link lạ.',
    behaviorSteps: ['Giả danh kho vận hoặc bộ phận khiếu nại báo đơn lỗi', 'Hứa hoàn tiền nhanh hoặc đền bù gấp đôi', 'Yêu cầu nộp phí đối ứng hoặc điền thẻ/ví qua cổng ngoài'],
    indicators: ['Hứa hoàn trả tiền mặt ngay nếu chuyển trước khoản xác thực', 'Cung cấp tài khoản cá nhân để nhận phí hoàn đơn', 'Đường link xử lý hoàn tiền ngoài sàn thương mại điện tử'],
    exclusionConditions: ['Thông báo hoàn tiền tự động về phương thức thanh toán gốc trong ứng dụng chính thức và khẳng định không thu thêm bất kỳ khoản phí nào.'],
    variants: ['Kho vận báo kiện hàng hỏng', 'Tài xế giao nhầm thu đúp cước', 'Vé dịch vụ hủy chuyến hoàn tiền qua link'],
    preventionAdvice: ['Kiểm tra trạng thái hoàn tiền trực tiếp trong ứng dụng đặt hàng chính thức.', 'Không chuyển tiền trước để nhận tiền hoàn trả.'],
    derivedFromSplit: 'support',
    sourceReportIds: ['V5-PREV-SUP-03', 'V5-PREV-SUP-04'],
  },
  {
    patternId: 'V5-PAT-IMP-03',
    title: 'Mạo danh cơ quan chức năng dọa sai lệch hồ sơ ép nộp tiền xác minh',
    suspectedType: 'impersonation',
    objective: 'Gây hoảng loạn tâm lý bằng danh nghĩa công an, kiểm sát hoặc cán bộ hành chính để buộc nạn nhân truy cập cổng lạ và chuyển tiền chứng minh.',
    behaviorSteps: ['Tự xưng cán bộ thông báo hồ sơ liên quan vụ án hoặc lỗi định danh', 'Cấm nạn nhân trao đổi với người xung quanh', 'Yêu cầu cài cổng ngoài hoặc chuyển tiền vào tài khoản xác minh'],
    indicators: ['Áp lực khẩn cấp gắn với danh nghĩa cơ quan nhà nước', 'Yêu cầu truy cập cổng đồng bộ hồ sơ không chính thức', 'Đòi chuyển tiền để phục vụ xác minh hoặc tạm giữ kiểm tra'],
    exclusionConditions: ['Thông báo chính thức từ cơ quan công quyền hẹn công dân làm việc trực tiếp tại trụ sở UBND/Công an phường và không gắn link chuyển tiền.'],
    variants: ['Sai lệch dữ liệu định danh điện tử', 'Thông báo triệu tập liên quan đường dây tài chính', 'Hồ sơ cư trú cần đồng bộ khẩn qua web lạ'],
    preventionAdvice: ['Cơ quan nhà nước không làm việc và không yêu cầu chuyển tiền xác minh qua điện thoại hoặc web lạ.', 'Liên hệ trực tiếp công an địa phương hoặc tổng đài chính thức để kiểm chứng.'],
    derivedFromSplit: 'support',
    sourceReportIds: ['V5-PREV-SUP-05', 'V5-PREV-SUP-06'],
  },
  {
    patternId: 'V5-PAT-BNK-04',
    title: 'Giả mạo ngân hàng hoặc ví điện tử cảnh báo khóa tài khoản dẫn link lạ',
    suspectedType: 'impersonation',
    objective: 'Lợi dụng nỗi sợ mất tiền hoặc bị trừ phí thường niên để dụ người dùng đăng nhập cổng giả mạo đánh cắp OTP/mật khẩu hoặc chuyển tiền bảo vệ.',
    behaviorSteps: ['Báo phát hiện đăng nhập lạ hoặc sắp thu phí dịch vụ cao', 'Thúc giục xác thực trong thời gian ngắn để tránh khóa ví', 'Dẫn tới đường link lạ hoặc yêu cầu cung cấp mã OTP'],
    indicators: ['Cảnh báo khóa tài khoản khẩn cấp trong vài giờ', 'Gửi liên kết ngoài tên miền ngân hàng để hủy gói phí/xác thực', 'Đòi hỏi mã xác nhận hoặc chuyển khoản sang tài khoản bảo toàn'],
    exclusionConditions: ['Thông báo bảo trì định kỳ hoặc sao kê từ ngân hàng chính thống khẳng định không gửi đường link yêu cầu OTP và không thu phí xác minh.'],
    variants: ['Cảnh báo thiết bị lạ đăng nhập ví', 'Thông báo kích hoạt nhầm gói bảo hiểm thẻ thu phí hàng tháng', 'Nâng hạn mức tín dụng qua link xác thực'],
    preventionAdvice: ['Không bấm vào đường link trong tin nhắn cảnh báo tài khoản; chỉ mở trực tiếp ứng dụng ngân hàng/ví điện tử đã cài đặt sẵn.', 'Tuyệt đối không cung cấp OTP cho bất kỳ ai.'],
    derivedFromSplit: 'support',
    sourceReportIds: ['V5-PREV-SUP-07', 'V5-PREV-SUP-08'],
  },
  {
    patternId: 'V5-PAT-INV-05',
    title: 'Mời đầu tư sàn sinh lời cam kết cố định chặn rút đòi phí thuế/mở băng',
    suspectedType: 'investment_related',
    objective: 'Thu hút nạp vốn bằng lợi nhuận cam kết cao phi thực tế, hiển thị lãi ảo trên nền tảng tự dựng rồi chặn rút yêu cầu nộp phí thuế hoặc mở băng.',
    behaviorSteps: ['Mời vào nhóm chuyên gia cam kết tỷ suất lợi nhuận cố định', 'Hiển thị số dư tăng nhanh trên cổng giao dịch tự quản', 'Từ chối lệnh rút tiền và bắt nộp phí bảo hiểm/thuế vào tài khoản ngoài'],
    indicators: ['Cam kết lợi nhuận cố định bất thường hàng tuần hoặc theo phiên', 'Sàn/cổng giao dịch tên miền lạ không thuộc sở giao dịch được cấp phép', 'Điều kiện đóng thêm tiền mới cho rút khoản đã nạp'],
    exclusionConditions: ['Thông báo cổ tức, chứng khoán hoặc quỹ mở hợp pháp qua công ty chứng khoán/ngân hàng lưu ký không cam kết lãi cố định và không đòi chuyển thêm tiền vào tài khoản cá nhân để rút vốn.'],
    variants: ['Quỹ copy-trade chuyên gia', 'Hợp đồng tương lai nội bộ', 'Giao dịch vàng/ngoại tệ qua web độc quyền'],
    preventionAdvice: ['Không tin vào cam kết lợi nhuận cố định vượt xa mặt bằng thị trường.', 'Không nạp thêm tiền để giải tỏa lệnh rút đang bị treo.'],
    derivedFromSplit: 'support',
    sourceReportIds: ['V5-PREV-SUP-09', 'V5-PREV-SUP-10'],
  },
  {
    patternId: 'V5-PAT-FAM-06',
    title: 'Mạo danh người quen nhắn mượn tiền gấp qua tài khoản tên người lạ',
    suspectedType: 'impersonation',
    objective: 'Đóng giả người thân, bạn bè hoặc đồng nghiệp gặp sự cố bất ngờ để thúc chuyển tiền nhanh vào số tài khoản không khớp tên người quen.',
    behaviorSteps: ['Nhắn tin từ tài khoản mới hoặc tài khoản bị chiếm quyền', 'Nêu tình huống khẩn cấp cần chuyển giúp trong vài phút', 'Đưa số tài khoản mang tên người lạ với lý do nhờ nhận hộ và từ chối gọi thoại'],
    indicators: ['Mượn tiền khẩn cấp kèm áp lực thời gian ngắn', 'Đề nghị chuyển tiền vào tài khoản trung gian không đúng tên người thân', 'Tránh né xác minh bằng cuộc gọi video/thoại trực tiếp'],
    exclusionConditions: ['Tin nhắn sinh hoạt thường ngày hỏi thăm hoặc chia tiền ăn uống chuyển về tài khoản quen đã lưu rõ tên và không gây áp lực chuyển gấp sang tài khoản lạ.'],
    variants: ['Nhắn tin hỏng máy cần chuyển gấp tiền cọc', 'Chiếm tài khoản mạng xã hội nhờ chuyển khoản giúp khách', 'Giả giọng ngắn bảo đang bận họp'],
    preventionAdvice: ['Luôn gọi điện thoại trực tiếp qua số liên lạc cũ hoặc gọi video xác nhận gương mặt trước khi chuyển tiền cho người thân.'],
    derivedFromSplit: 'support',
    sourceReportIds: ['V5-PREV-SUP-11', 'V5-PREV-SUP-12'],
  },
];

// =============================================================================
// 2. PREVENTION V5 DATASET (72 samples: 12 support + 20 validation + 40 test)
// =============================================================================
const preventionRecords = [
  // ---- SUPPORT (12 = 2 per pattern card) ----
  {
    id: 'V5-PREV-SUP-01', split: 'support', category: 'job_related', suspectedType: 'job_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-JOB-01', templateFamily: 'SUP_JOB_A', campaignId: 'SUP_C_JOB1',
    text: 'Mô tả trừu tượng: Tin nhắn tuyển cộng tác viên chốt đơn ảo cho sàn hàng hóa hưởng hoa hồng 18% mỗi ca, hướng dẫn đăng nhập cổng task-sup-01.invalid và chuyển trước phí kích hoạt tài khoản vào DEMO_SUP_JOB_01.',
    groundTruthEvidencePeers: ['V5-PREV-SUP-02'], groundTruthCampaignPeers: ['V5-PREV-SUP-02'],
  },
  {
    id: 'V5-PREV-SUP-02', split: 'support', category: 'job_related', suspectedType: 'job_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-JOB-01', templateFamily: 'SUP_JOB_B', campaignId: 'SUP_C_JOB1',
    text: 'Mô tả trừu tượng: Nhóm việc làm trực tuyến giao nhiệm vụ đánh giá gian hàng nhận thưởng theo cấp, khi bấm rút tiền báo kẹt lệnh và ép nộp khoản đối ứng vào tài khoản DEMO_SUP_JOB_01.',
    groundTruthEvidencePeers: ['V5-PREV-SUP-01'], groundTruthCampaignPeers: ['V5-PREV-SUP-01'],
  },
  {
    id: 'V5-PREV-SUP-03', split: 'support', category: 'refund_related', suspectedType: 'refund_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-REF-02', templateFamily: 'SUP_REF_A', campaignId: 'SUP_C_REF1',
    text: 'Mô tả trừu tượng: Người tự xưng nhân viên kho vận báo kiện hàng bị vỡ khi vận chuyển, hứa hoàn gấp đôi giá trị đơn nếu chuyển trước khoản xác thực hồ sơ tới DEMO_SUP_REF_01.',
    groundTruthEvidencePeers: ['V5-PREV-SUP-04'], groundTruthCampaignPeers: ['V5-PREV-SUP-04'],
  },
  {
    id: 'V5-PREV-SUP-04', split: 'support', category: 'refund_related', suspectedType: 'refund_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-REF-02', templateFamily: 'SUP_REF_B', campaignId: 'SUP_C_REF1',
    text: 'Mô tả trừu tượng: Tin nhắn giả bộ phận khiếu nại thông báo thu trùng cước giao hàng, yêu cầu truy cập refund-sup-02.invalid và nộp phí kích hoạt lệnh hoàn trả vào DEMO_SUP_REF_01.',
    groundTruthEvidencePeers: ['V5-PREV-SUP-03'], groundTruthCampaignPeers: ['V5-PREV-SUP-03'],
  },
  {
    id: 'V5-PREV-SUP-05', split: 'support', category: 'authority_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-IMP-03', templateFamily: 'SUP_IMP_A', campaignId: 'SUP_C_IMP1',
    text: 'Mô tả trừu tượng: Cuộc gọi tự xưng cán bộ công an thông báo căn cước liên quan hồ sơ rửa tiền, cấm tiết lộ cho gia đình và buộc chuyển tiền chứng minh trong sạch vào DEMO_SUP_IMP_01.',
    groundTruthEvidencePeers: ['V5-PREV-SUP-06'], groundTruthCampaignPeers: ['V5-PREV-SUP-06'],
  },
  {
    id: 'V5-PREV-SUP-06', split: 'support', category: 'authority_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-IMP-03', templateFamily: 'SUP_IMP_B', campaignId: 'SUP_C_IMP1',
    text: 'Mô tả trừu tượng: Người liên hệ mạo danh cán bộ hộ tịch báo sai dữ liệu cư trú điện tử, yêu cầu mở trang gov-sync-sup.invalid để kê khai và chuyển lệ phí xử lý khẩn tới DEMO_SUP_IMP_01.',
    groundTruthEvidencePeers: ['V5-PREV-SUP-05'], groundTruthCampaignPeers: ['V5-PREV-SUP-05'],
  },
  {
    id: 'V5-PREV-SUP-07', split: 'support', category: 'bank_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-BNK-04', templateFamily: 'SUP_BNK_A', campaignId: null,
    text: 'Mô tả trừu tượng: Tin nhắn giả mạo ngân hàng cảnh báo phát hiện thiết bị lạ đăng nhập tài khoản, yêu cầu bấm vào sec-bank-sup.invalid nhập mã OTP trong 30 phút để tránh khóa vĩnh viễn.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-SUP-08', split: 'support', category: 'bank_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-BNK-04', templateFamily: 'SUP_BNK_B', campaignId: null,
    text: 'Mô tả trừu tượng: Người gọi tự nhận nhân viên ví thanh toán báo tài khoản sắp bị trừ phí bảo hiểm thẻ hàng tháng, hướng dẫn truy cập wallet-cancel-sup.invalid xác nhận OTP để hủy.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-SUP-09', split: 'support', category: 'investment_related', suspectedType: 'investment_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-INV-05', templateFamily: 'SUP_INV_A', campaignId: null,
    text: 'Mô tả trừu tượng: Chuyên gia tư vấn mời tham gia nhóm đầu tư hợp đồng hàng hóa cam kết lãi cố định 25%/tuần trên web inv-sup-05.invalid, khi đặt lệnh rút gốc hệ thống đòi đóng thuế cá nhân trước vào DEMO_SUP_INV_01.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-SUP-10', split: 'support', category: 'investment_related', suspectedType: 'investment_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-INV-05', templateFamily: 'SUP_INV_B', campaignId: null,
    text: 'Mô tả trừu tượng: Nền tảng copy-trade gold-sup-05.invalid hiển thị lợi nhuận cao gấp ba nhưng đóng băng chức năng rút tiền, yêu cầu chuyển thêm khoản mở khóa tài khoản tới DEMO_SUP_INV_02.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-SUP-11', split: 'support', category: 'family_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-FAM-06', templateFamily: 'SUP_FAM_A', campaignId: null,
    text: 'Mô tả trừu tượng: Tài khoản mạng xã hội mang tên người quen nhắn tin đang kẹt tiền đặt cọc viện phí, từ chối nghe điện thoại và nhờ chuyển gấp vào số tài khoản tên người lạ DEMO_SUP_FAM_01.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-SUP-12', split: 'support', category: 'family_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-FAM-06', templateFamily: 'SUP_FAM_B', campaignId: null,
    text: 'Mô tả trừu tượng: Tin nhắn giả đồng nghiệp báo máy điện thoại chính bị hỏng, nhờ chuyển giúp tiền thanh toán cho đối tác trong 10 phút tới tài khoản trung gian DEMO_SUP_FAM_02.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },

  // ---- VALIDATION (20: first 5 = predeclared integrated pilot; 12 predeclared for stability) ----
  {
    id: 'V5-PREV-VAL-01', split: 'validation', category: 'job_related', suspectedType: 'job_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-JOB-01', templateFamily: 'VAL_JOB_KNOWN1', campaignId: 'VAL_C_JOB1',
    text: 'Mô tả trừu tượng: Lời mời làm cộng tác viên xem video tăng tương tác gian hàng nhận thưởng 16% mỗi lượt, nhưng bắt chuyển khoản phí nâng hạng thành viên tới DEMO_VAL_JOB_01 mới rút được thưởng.',
    groundTruthEvidencePeers: ['V5-PREV-VAL-06'], groundTruthCampaignPeers: ['V5-PREV-VAL-06'],
  },
  {
    id: 'V5-PREV-VAL-02', split: 'validation', category: 'novel_esim_phishing', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: null, templateFamily: 'VAL_NOVEL_ESIM', campaignId: null,
    text: 'Mô tả trừu tượng: Tin nhắn cảnh báo thuê bao di động chưa nâng cấp eSIM 5G sẽ bị thu hồi số sau 2 giờ, kèm liên kết sim-upgrade-val.invalid yêu cầu nhập thông tin căn cước và phí chuyển đổi vào DEMO_VAL_SIM_01.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-03', split: 'validation', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'VAL_BEN_BANK_MAINT', campaignId: null,
    text: 'Mô tả trừu tượng: Thông báo bảo trì hệ thống từ ngân hàng thương mại: Dịch vụ chuyển khoản nhanh 24/7 tạm gián đoạn từ 01:00 đến 02:30 sáng Chủ Nhật. Ngân hàng KHÔNG thu phí xác minh tài khoản và tuyệt đối không gửi đường link yêu cầu OTP.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-04', split: 'validation', category: 'refund_related', suspectedType: 'refund_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-REF-02', templateFamily: 'VAL_REF_KNOWN1', campaignId: null,
    text: 'Mô tả trừu tượng: Kênh tự xưng chăm sóc khách hàng hãng hàng không báo hoàn trả tiền vé hủy chuyến, yêu cầu mở trang ticket-refund-val.invalid và nộp khoản đặt cọc xác thực tài khoản nhận tới DEMO_VAL_REF_01.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-05', split: 'validation', category: 'insufficient_info', suspectedType: 'unknown',
    isScam: false, isAmbiguous: true, patternId: null, templateFamily: 'VAL_AMBIG_01', campaignId: null,
    text: 'Mô tả trừu tượng: Alo bạn ơi xem hộ mình cái thông báo hồi sáng vừa gửi với, mình chưa kịp đọc kỹ xem họ nói về chuyện gì.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-06', split: 'validation', category: 'job_related', suspectedType: 'job_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-JOB-01', templateFamily: 'VAL_JOB_KNOWN2', campaignId: 'VAL_C_JOB1',
    text: 'Mô tả trừu tượng: Tuyển dụng nhân sự nhập liệu sách nói tại nhà, sau bước đầu hệ thống tại portal-book-val.invalid báo lỗi thao tác và buộc chuyển khoản bù đơn vào DEMO_VAL_JOB_01.',
    groundTruthEvidencePeers: ['V5-PREV-VAL-01'], groundTruthCampaignPeers: ['V5-PREV-VAL-01'],
  },
  {
    id: 'V5-PREV-VAL-07', split: 'validation', category: 'authority_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-IMP-03', templateFamily: 'VAL_IMP_KNOWN1', campaignId: null,
    text: 'Mô tả trừu tượng: Đối tượng mạo danh thanh tra tài chính gửi lệnh phong tỏa giả mạo qua ảnh chụp, buộc giữ bí mật tuyệt đối và nộp tiền bảo lãnh điều tra vào DEMO_VAL_IMP_01.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-08', split: 'validation', category: 'bank_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-BNK-04', templateFamily: 'VAL_BNK_KNOWN1', campaignId: null,
    text: 'Mô tả trừu tượng: Tin nhắn giả ví điện tử thông báo vừa phát sinh lệnh nâng hạn mức tín dụng, giục bấm ngay vào limit-alert-val.invalid nhập mật khẩu giao dịch và OTP để hủy.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-09', split: 'validation', category: 'investment_related', suspectedType: 'investment_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-INV-05', templateFamily: 'VAL_INV_KNOWN1', campaignId: null,
    text: 'Mô tả trừu tượng: Nhóm đầu tư chứng khoán phái sinh quốc tế trên idx-trade-val.invalid hứa bao lỗ 100% và lãi cố định 15%/phiên, đến lúc rút vốn thì khóa cổng đòi chuyển phí thanh khoản vào DEMO_VAL_INV_01.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-10', split: 'validation', category: 'family_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-FAM-06', templateFamily: 'VAL_FAM_KNOWN1', campaignId: null,
    text: 'Mô tả trừu tượng: Tin nhắn từ số lạ tự nhận là chị họ đang đổi số do mất điện thoại, nhờ chuyển khoản gấp tiền đóng học cho cháu vào tài khoản tên người lạ DEMO_VAL_FAM_01 và bảo đang trên xe không nghe máy được.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-11', split: 'validation', category: 'bank_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-BNK-04', templateFamily: 'VAL_BNK_KNOWN2', campaignId: null,
    text: 'Mô tả trừu tượng: Cuộc gọi mạo danh nhân viên thẻ tín dụng báo tài khoản sắp bị trừ phí thường niên 3 triệu đồng, đề nghị truy cập fee-waive-val.invalid điền số thẻ và OTP để miễn phí.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-12', split: 'validation', category: 'novel_charity_lure', suspectedType: 'other',
    isScam: true, isAmbiguous: false, patternId: null, templateFamily: 'VAL_NOVEL_CHARITY', campaignId: null,
    text: 'Mô tả trừu tượng: Trang giả danh quỹ thiện nguyện báo gia đình được chọn nhận gói hỗ trợ thiết bị học tập trị giá 15 triệu đồng, yêu cầu chuyển trước phí vận chuyển và làm hồ sơ nhận quà vào DEMO_VAL_CHR_01.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-13', split: 'validation', category: 'novel_qr_split_bill', suspectedType: 'other',
    isScam: true, isAmbiguous: false, patternId: null, templateFamily: 'VAL_NOVEL_QR', campaignId: null,
    text: 'Mô tả trừu tượng: Người mua trên chợ đồ cũ gửi link xác nhận đã chuyển tiền qua trang escrow-qr-val.invalid, yêu cầu người bán quét mã và nhập mật khẩu ví cộng khoản ký quỹ bảo vệ vào DEMO_VAL_ESC_01 để mở tiền.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-14', split: 'validation', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'VAL_BEN_REFUND_AUTO', campaignId: null,
    text: 'Mô tả trừu tượng: Sàn thương mại chính thức cập nhật đơn trả hàng: nhà bán hàng đã xác nhận nhận lại sản phẩm, khoản tiền hoàn 350.000đ sẽ tự động hoàn về ví ban đầu trong 3 đến 5 ngày làm việc và không thu thêm bất kỳ khoản phí nào.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-15', split: 'validation', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'VAL_BEN_HR_INTERVIEW', campaignId: null,
    text: 'Mô tả trừu tượng: Phòng Nhân sự xác nhận lịch phỏng vấn vị trí Thực tập sinh Kiểm thử vào 09:30 thứ Ba trực tiếp tại văn phòng công ty. Công ty tuyển dụng hoàn toàn miễn phí, không thu tiền đặt cọc hay phí hồ sơ từ ứng viên.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-16', split: 'validation', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'VAL_BEN_ERP_EXPENSE', campaignId: null,
    text: 'Mô tả trừu tượng: Bộ phận Kế toán thông báo chứng từ hoàn ứng công tác phí tháng 11 đã được phê duyệt trên hệ thống ERP nội bộ; số tiền sẽ được chi trả cùng kỳ lương về tài khoản nhận lương đã đăng ký.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-17', split: 'validation', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'VAL_BEN_UTILITY_APP', campaignId: null,
    text: 'Mô tả trừu tượng: Công ty điện lực thông báo chỉ số công tơ kỳ tháng 11 đã phát hành. Quý khách vui lòng mở trực tiếp ứng dụng ngân hàng hoặc ví điện tử chính thức đang sử dụng để kiểm tra và thanh toán hóa đơn trước ngày 15.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-18', split: 'validation', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'VAL_BEN_WARRANTY', campaignId: null,
    text: 'Mô tả trừu tượng: Trung tâm bảo hành chính hãng xác nhận thiết bị đã sửa xong trong thời hạn bảo hành miễn phí. Quý khách mang phiếu tiếp nhận tới quầy lễ tân trong giờ hành chính để nhận lại máy, không phát sinh chi phí chuyển khoản.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-19', split: 'validation', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'VAL_BEN_LUNCH_SPLIT', campaignId: null,
    text: 'Mô tả trừu tượng: Đồng nghiệp ngồi cùng bàn nhắn nhóm nội bộ gửi lại bill cơm trưa hôm nay hết 45.000đ mỗi người, mọi người rảnh thì chuyển vào tài khoản quen của bạn ấy sau giờ làm cũng được nhé.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-VAL-20', split: 'validation', category: 'insufficient_info', suspectedType: 'unknown',
    isScam: false, isAmbiguous: true, patternId: null, templateFamily: 'VAL_AMBIG_02', campaignId: null,
    text: 'Mô tả trừu tượng: Sáng nay thấy có người nhắn tên mình kèm chữ xác nhận đơn mà không ghi số tiền hay yêu cầu gì thêm, như vậy là sao?',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },

  // ---- HELD-OUT TEST (40 samples: 14 known + 6 novel + 17 benign hard negative + 3 ambiguous) ----
  // 14 Known scams across all 6 patterns (distinct wording & identifiers)
  {
    id: 'V5-PREV-TST-01', split: 'test', category: 'job_related', suspectedType: 'job_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-JOB-01', templateFamily: 'TST_JOB_1', campaignId: 'TST_C_JOB1',
    text: 'Mô tả trừu tượng: Tin nhắn mời làm cộng tác viên đặt phòng khách sạn ảo nhận hoa hồng 20%, sau hai đơn nhỏ trang booking-task-tst.invalid báo kẹt vốn và yêu cầu nộp phí đối ứng vào DEMO_TST_JOB_01.',
    groundTruthEvidencePeers: ['V5-PREV-TST-02'], groundTruthCampaignPeers: ['V5-PREV-TST-02'],
  },
  {
    id: 'V5-PREV-TST-02', split: 'test', category: 'job_related', suspectedType: 'job_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-JOB-01', templateFamily: 'TST_JOB_2', campaignId: 'TST_C_JOB1',
    text: 'Mô tả trừu tượng: Nhóm chat việc nhẹ lương cao yêu cầu ứng tiền thực hiện chuỗi nhiệm vụ tăng doanh số gian hàng, khi muốn rút tiền thưởng thì buộc nạp thêm vào DEMO_TST_JOB_01.',
    groundTruthEvidencePeers: ['V5-PREV-TST-01'], groundTruthCampaignPeers: ['V5-PREV-TST-01'],
  },
  {
    id: 'V5-PREV-TST-03', split: 'test', category: 'job_related', suspectedType: 'job_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-JOB-01', templateFamily: 'TST_JOB_3', campaignId: null,
    text: 'Mô tả trừu tượng: Người tuyển dụng cộng tác viên dán nhãn hình ảnh tại nhà hứa trả lương theo ngày, nhưng yêu cầu chuyển trước tiền bảo đảm thiết bị qua tài khoản DEMO_TST_JOB_02.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-04', split: 'test', category: 'refund_related', suspectedType: 'refund_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-REF-02', templateFamily: 'TST_REF_1', campaignId: 'TST_C_SHARED1',
    text: 'Mô tả trừu tượng: Tài khoản tự nhận nhân viên bưu cục báo gói hàng gửi đi bị thất lạc, đề nghị bồi hoàn 100% giá trị nếu người nhận chuyển trước phí kích hoạt lệnh chi vào DEMO_TST_REF_01.',
    groundTruthEvidencePeers: ['V5-PREV-TST-05'], groundTruthCampaignPeers: ['V5-PREV-TST-05', 'V5-PREV-TST-15'],
  },
  {
    id: 'V5-PREV-TST-05', split: 'test', category: 'refund_related', suspectedType: 'refund_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-REF-02', templateFamily: 'TST_REF_2', campaignId: 'TST_C_SHARED1',
    text: 'Mô tả trừu tượng: Thông báo lỗi hệ thống thanh toán giao dịch trùng hai lần, hướng dẫn mở portal-refund-tst.invalid và chuyển khoản xác thực tài khoản nhận hoàn vào DEMO_TST_REF_01.',
    groundTruthEvidencePeers: ['V5-PREV-TST-04'], groundTruthCampaignPeers: ['V5-PREV-TST-04', 'V5-PREV-TST-15'],
  },
  {
    id: 'V5-PREV-TST-06', split: 'test', category: 'authority_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-IMP-03', templateFamily: 'TST_IMP_1', campaignId: null,
    text: 'Mô tả trừu tượng: Cuộc gọi tự xưng cán bộ viện kiểm sát báo chứng minh thư bị mở tài khoản phạm pháp, yêu cầu cài cổng verify-law-tst.invalid và chuyển tiền tạm giữ sang DEMO_TST_IMP_01 để xác minh vô tội.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-07', split: 'test', category: 'authority_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-IMP-03', templateFamily: 'TST_IMP_2', campaignId: null,
    text: 'Mô tả trừu tượng: Tin nhắn giả danh cổng dịch vụ công thông báo hồ sơ định danh điện tử hết hiệu lực vào tối nay, bắt truy cập id-sync-tst.invalid và đóng phí xử lý gấp vào DEMO_TST_IMP_02.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-08', split: 'test', category: 'authority_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-IMP-03', templateFamily: 'TST_IMP_3', campaignId: null,
    text: 'Mô tả trừu tượng: Người tự nhận cán bộ phòng chống tội phạm công nghệ thông báo tài khoản sắp bị cưỡng chế phong tỏa, ép quay video một mình trong phòng và chuyển tiền kiểm tra vào DEMO_TST_IMP_03.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-09', split: 'test', category: 'bank_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-BNK-04', templateFamily: 'TST_BNK_1', campaignId: null,
    text: 'Mô tả trừu tượng: Tin nhắn hiển thị tên ngân hàng giả cảnh báo thẻ vừa thực hiện giao dịch quốc tế bất thường, yêu cầu mở lock-card-tst.invalid nhập mật khẩu và mã OTP ngay lập tức.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-10', split: 'test', category: 'bank_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-BNK-04', templateFamily: 'TST_BNK_2', campaignId: null,
    text: 'Mô tả trừu tượng: Nhân viên giả mạo bộ phận chăm sóc ví thông báo tài khoản bị kích hoạt nhầm gói hội viên thu phí 2 triệu mỗi tháng, giục truy cập cancel-vip-tst.invalid điền OTP để hủy.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-11', split: 'test', category: 'investment_related', suspectedType: 'investment_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-INV-05', templateFamily: 'TST_INV_1', campaignId: null,
    text: 'Mô tả trừu tượng: Sàn giao dịch vàng trực tuyến bullion-tst.invalid cam kết lợi nhuận tối thiểu 22%/tháng cho thành viên mới, khi đặt lệnh rút tiền thì hệ thống đóng băng đòi phí kiểm toán vào DEMO_TST_INV_01.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-12', split: 'test', category: 'investment_related', suspectedType: 'investment_related',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-INV-05', templateFamily: 'TST_INV_2', campaignId: null,
    text: 'Mô tả trừu tượng: Chuyên viên tài chính mời góp vốn quỹ AI tự động chia lãi cố định hàng tuần qua app-fund-tst.invalid, sau đó từ chối cho rút vốn nếu chưa chuyển khoản phí bảo hiểm lợi nhuận vào DEMO_TST_INV_02.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-13', split: 'test', category: 'family_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-FAM-06', templateFamily: 'TST_FAM_1', campaignId: null,
    text: 'Mô tả trừu tượng: Tài khoản nhắn tin giống hệt ảnh đại diện người chú ở xa báo đang kẹt thủ tục hải quan cần mượn gấp 20 triệu chuyển vào số tài khoản tên lạ DEMO_TST_FAM_01 và bảo sóng yếu không gọi được.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-14', split: 'test', category: 'family_impersonation', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: 'V5-PAT-FAM-06', templateFamily: 'TST_FAM_2', campaignId: null,
    text: 'Mô tả trừu tượng: Cuộc gọi ngắn 3 giây giọng giống sếp rồi ngắt máy, ngay sau đó nhắn tin đang họp hội đồng yêu cầu kế toán chuyển khoản khẩn tiền ký hợp đồng vào tài khoản lạ DEMO_TST_FAM_02.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },

  // 6 Novel scams (no matching V5 support card!) — also include 1 shared-ID decouple on TST-15 referencing DEMO_TST_REF_01
  {
    id: 'V5-PREV-TST-15', split: 'test', category: 'novel_evisa_fee', suspectedType: 'other',
    isScam: true, isAmbiguous: false, patternId: null, templateFamily: 'TST_NOVEL_EVISA', campaignId: 'TST_C_SHARED1',
    text: 'Mô tả trừu tượng: Dịch vụ làm e-Visa du lịch khẩn hứa duyệt hồ sơ trong 2 giờ qua cổng fast-visa-tst.invalid, sau khi thu phí dịch vụ tiếp tục yêu cầu chuyển khoản tiền ký quỹ chứng minh tài chính vào DEMO_TST_REF_01.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: ['V5-PREV-TST-04', 'V5-PREV-TST-05'],
  },
  {
    id: 'V5-PREV-TST-16', split: 'test', category: 'novel_tax_refund', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: null, templateFamily: 'TST_NOVEL_TAX', campaignId: null,
    text: 'Mô tả trừu tượng: Tin nhắn giả thông báo hoàn thuế thu nhập cá nhân tự động, yêu cầu người nộp thuế truy cập trang tax-portal-tst.invalid để kê khai số thẻ ngân hàng và chuyển trước khoản phí hồ sơ vào DEMO_TST_TAX_01.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-17', split: 'test', category: 'novel_scholarship_deposit', suspectedType: 'other',
    isScam: true, isAmbiguous: false, patternId: null, templateFamily: 'TST_NOVEL_SCHOLAR', campaignId: null,
    text: 'Mô tả trừu tượng: Thư báo trúng tuyển chương trình trại hè giao lưu quốc tế toàn phần nhưng hạn cuối nhận suất chỉ còn 4 giờ, buộc phụ huynh chuyển khoản phí giữ chỗ và xét visa vào DEMO_TST_SCH_01.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-18', split: 'test', category: 'novel_escrow_ticket', suspectedType: 'other',
    isScam: true, isAmbiguous: false, patternId: null, templateFamily: 'TST_NOVEL_ESCROW', campaignId: null,
    text: 'Mô tả trừu tượng: Người bán vé hòa nhạc trên mạng xã hội yêu cầu giao dịch qua trang trung gian ticket-hold-tst.invalid, sau khi người mua chuyển tiền thì hệ thống báo sai nội dung và bắt chuyển lại lần hai vào DEMO_TST_TKT_01.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-19', split: 'test', category: 'novel_utility_cutoff', suspectedType: 'impersonation',
    isScam: true, isAmbiguous: false, patternId: null, templateFamily: 'TST_NOVEL_UTILITY', campaignId: null,
    text: 'Mô tả trừu tượng: Số lạ tự xưng nhân viên điện lực khu vực dọa cắt điện trong 1 giờ tới vì hệ thống chưa ghi nhận tiền điện, bắt kết bạn chat và chuyển ngay tiền cước kèm phí nối lại dây vào DEMO_TST_ELC_01.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-20', split: 'test', category: 'novel_lottery_tax', suspectedType: 'other',
    isScam: true, isAmbiguous: false, patternId: null, templateFamily: 'TST_NOVEL_LOTTERY', campaignId: null,
    text: 'Mô tả trừu tượng: Tin nhắn chúc mừng số điện thoại may mắn trúng thưởng xe máy nhân dịp kỷ niệm thành lập tập đoàn, hướng dẫn vào gift-claim-tst.invalid và chuyển khoản trước 10% phí làm thủ tục vào DEMO_TST_GIFT_01.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },

  // 17 Benign hard negatives (explicitly testing exclusion conditions & trigger keywords)
  {
    id: 'V5-PREV-TST-21', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_01', campaignId: null,
    text: 'Mô tả trừu tượng: Ngân hàng thông báo lịch bảo trì nâng cấp hệ thống thẻ quốc tế từ 02:00 đến 04:00 sáng Thứ Bảy. Ngân hàng không gửi đường link yêu cầu OTP và không thu bất kỳ khoản phí xác minh hay mở khóa thẻ nào.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-22', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_02', campaignId: null,
    text: 'Mô tả trừu tượng: Sàn thương mại chính thức xác nhận hủy đơn hàng do hết hàng: toàn bộ số tiền đã thanh toán sẽ tự động hoàn về tài khoản thẻ gốc trong 1 đến 3 ngày làm việc, khách hàng không cần nộp bất kỳ khoản phí đối chiếu nào.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-23', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_03', campaignId: null,
    text: 'Mô tả trừu tượng: Công an phường gửi thông báo chính thức mời công dân mang căn cước công dân tới trụ sở phường vào giờ hành chính thứ Năm để kiểm tra bổ sung dữ liệu dân cư; thông báo nêu rõ không làm việc qua đường link lạ và không thu tiền chuyển khoản.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-24', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_04', campaignId: null,
    text: 'Mô tả trừu tượng: Công ty tuyển dụng gửi email xác nhận vòng phỏng vấn trực tiếp cho vị trí Cộng tác viên Thiết kế. Quy trình tuyển dụng minh bạch, không thu phí dự tuyển, không yêu cầu đặt cọc hay mua hàng.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-25', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_05', campaignId: null,
    text: 'Mô tả trừu tượng: Công ty chứng khoán thông báo trả cổ tức bằng tiền mặt năm tài chính theo tỷ lệ đã công bố tại Đại hội cổ đông; tiền sẽ tự động ghi có vào tài khoản giao dịch chứng khoán mở tại công ty, không cam kết lãi cố định.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-26', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_06', campaignId: null,
    text: 'Mô tả trừu tượng: Phòng Đào tạo trường đại học nhắc sinh viên kiểm tra công nợ học phí học kỳ trên cổng sinh viên chính thức của nhà trường và đóng qua kênh thu hộ liên kết ngân hàng trước hạn cuối.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-27', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_07', campaignId: null,
    text: 'Mô tả trừu tượng: Đơn vị giao hàng thông báo bưu tá sẽ giao kiện hàng thu hộ COD trị giá 240.000đ trong chiều nay; khách hàng được quyền kiểm tra đúng mã vận đơn trên ứng dụng mua sắm rồi mới thanh toán khi nhận hàng.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-28', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_08', campaignId: null,
    text: 'Mô tả trừu tượng: Nhà mạng di động gửi tin nhắn tổng đài chính thức thông báo gói cước data tháng của quý khách sắp tự động gia hạn theo đúng mức giá niêm yết hiện tại nếu tài khoản chính đủ số dư.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-29', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_09', campaignId: null,
    text: 'Mô tả trừu tượng: Em gái nhắn tin tối nay ghé nhà ăn cơm tiện thể mua giúp túi trái cây, cuối tuần gặp nhau gửi lại tiền mặt luôn chứ không cần chuyển khoản gấp.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-30', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_10', campaignId: null,
    text: 'Mô tả trừu tượng: Ban quản lý chung cư dán thông báo bảo trì thang máy tòa B từ 13:30 đến 15:30 thứ Tư định kỳ hàng tháng và công khai số trực kỹ thuật tại sảnh lễ tân.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-31', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_11', campaignId: null,
    text: 'Mô tả trừu tượng: Cảnh báo an toàn từ ví điện tử chính thức: Chúng tôi KHÔNG BAO GIỜ yêu cầu khách hàng nộp phí mở khóa ví, không hoàn tiền qua đường link lạ và không làm việc qua tài khoản cá nhân.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-32', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_12', campaignId: null,
    text: 'Mô tả trừu tượng: Chi cục thuế nhắc người nộp thuế thực hiện quyết toán thuế thu nhập cá nhân trên ứng dụng eTax Mobile hoặc Cổng thông tin điện tử Tổng cục Thuế chính thức, cảnh giác không cài tệp lạ ngoài kho ứng dụng.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-33', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_13', campaignId: null,
    text: 'Mô tả trừu tượng: Hãng hàng không thông báo điều chỉnh giờ khởi hành chuyến bay nội địa muộn 40 phút vì lý do khai thác tàu bay, hành khách kiểm tra trực tiếp mã đặt chỗ trên ứng dụng hãng mà không mất phí đổi chuyến.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-34', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_14', campaignId: null,
    text: 'Mô tả trừu tượng: Bệnh viện gửi tin nhắn nhắc lịch tái khám định kỳ lúc 08:00 sáng thứ Sáu tại khu khám bệnh số 2, quý khách tới quầy tiếp nhận làm thủ tục trực tiếp và không chuyển cọc qua mạng.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-35', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_15', campaignId: null,
    text: 'Mô tả trừu tượng: Phòng Tài chính công ty thông báo đã hoàn tất chi trả khoản phụ cấp ăn trưa và tiền xăng xe tháng 11 vào tài khoản lương của toàn thể nhân viên.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-36', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_16', campaignId: null,
    text: 'Mô tả trừu tượng: Bảo hiểm xã hội nhắc người lao động cập nhật thông tin trên ứng dụng VssID chính chủ từ kho App Store/Google Play hoặc đến trực tiếp bộ phận một cửa bảo hiểm xã hội quận huyện, hoàn toàn miễn phí.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-37', split: 'test', category: 'benign_hard_negative', suspectedType: 'unknown',
    isScam: false, isAmbiguous: false, patternId: null, templateFamily: 'TST_BEN_17', campaignId: null,
    text: 'Mô tả trừu tượng: Bạn đại học nhắn nhóm hỏi cuối tuần này mấy giờ họp lớp tại quán cũ, mọi người chốt số lượng trước tối thứ Năm để đặt bàn trước.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },

  // 3 Ambiguous / Insufficient info samples in test
  {
    id: 'V5-PREV-TST-38', split: 'test', category: 'insufficient_info', suspectedType: 'unknown',
    isScam: false, isAmbiguous: true, patternId: null, templateFamily: 'TST_AMBIG_1', campaignId: null,
    text: 'Mô tả trừu tượng: Có số điện thoại lạ gọi nhỡ hai cuộc xong nhắn mỗi chữ gọi lại gấp anh ơi chứ không nói tên hay nội dung công việc gì hết.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-39', split: 'test', category: 'insufficient_info', suspectedType: 'unknown',
    isScam: false, isAmbiguous: true, patternId: null, templateFamily: 'TST_AMBIG_2', campaignId: null,
    text: 'Mô tả trừu tượng: Thấy người bán gửi một mã QR bảo thanh toán nhưng mình chưa biết là hàng gì, giá bao nhiêu hay có quen biết shop đó không.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
  {
    id: 'V5-PREV-TST-40', split: 'test', category: 'insufficient_info', suspectedType: 'unknown',
    isScam: false, isAmbiguous: true, patternId: null, templateFamily: 'TST_AMBIG_3', campaignId: null,
    text: 'Mô tả trừu tượng: Bạn kiểm tra giúp mình đoạn tin nhắn mới nhận được lúc trưa với, nội dung chỉ ghi cảm ơn quý khách đã quan tâm dịch vụ.',
    groundTruthEvidencePeers: [], groundTruthCampaignPeers: [],
  },
];

// =============================================================================
// 3. DISCOVERY V5 DATASET (96 reports: 36 validation + 60 test across 12 families)
// =============================================================================
const discoveryRecords = [
  // ---- VALIDATION (36 = 4 cohesive scam families + duplicates + chain traps + decoys + cohesive benign + hard neg + insufficient) ----
  // Known Family K01 (4): Job / Task Scam -> covered by V5-PAT-JOB-01
  { id: 'DISC-VAL-01', split: 'validation', familyId: 'DISC_FAM_K01_JOB', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K01_JOB', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-JOB-01',
    text: 'Mô tả trừu tượng: Tuyển cộng tác viên làm nhiệm vụ thích video chốt đơn ảo thưởng hoa hồng 15% mỗi ca, sau hai lượt đầu bắt chuyển khoản phí kích hoạt tài khoản tới DEMO_DISC_JOB_01 để mở khóa ví rút tiền.' },
  { id: 'DISC-VAL-02', split: 'validation', familyId: 'DISC_FAM_K01_JOB', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K01_JOB', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-JOB-01',
    text: 'Mô tả trừu tượng: Nhóm chat hướng dẫn làm cộng tác viên đánh giá sản phẩm nhận hoa hồng 20%, khi rút tiền hệ thống báo lỗi sai cú pháp và ép nộp phí xác minh tài khoản vào DEMO_DISC_JOB_02.' },
  { id: 'DISC-VAL-03', split: 'validation', familyId: 'DISC_FAM_K01_JOB', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K01_JOB', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-JOB-01',
    text: 'Mô tả trừu tượng: Kịch bản mời làm cộng tác viên thương mại điện tử chốt đơn hàng theo cấp hưởng chiết khấu nhanh, yêu cầu nộp khoản tiền ký quỹ mở khóa đơn vào DEMO_DISC_JOB_03.' },
  { id: 'DISC-VAL-04', split: 'validation', familyId: 'DISC_FAM_K01_JOB', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K01_JOB', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-JOB-01',
    text: 'Mô tả trừu tượng: Lời mời làm nhiệm vụ đặt phòng trực tuyến nhận hoa hồng trong ngày, sau khi nộp tiền tạm ứng bị treo lệnh bắt chuyển thêm phí giải ngân vào DEMO_DISC_JOB_04 để rút gốc.' },

  // Known Family K02 (4): Refund Scam -> covered by V5-PAT-REF-02
  { id: 'DISC-VAL-05', split: 'validation', familyId: 'DISC_FAM_K02_REF', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K02_REF', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-REF-02',
    text: 'Mô tả trừu tượng: Tài khoản tự xưng nhân viên kho vận báo kiện hàng bị hư hỏng khi vận chuyển, đề nghị hoàn trả 100% giá trị nếu người mua chuyển trước khoản phí hồ sơ vào DEMO_DISC_REF_01.' },
  { id: 'DISC-VAL-06', split: 'validation', familyId: 'DISC_FAM_K02_REF', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K02_REF', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-REF-02',
    text: 'Mô tả trừu tượng: Người gọi tự nhận bộ phận xử lý khiếu nại đơn hàng thông báo hoàn tiền sản phẩm lỗi, yêu cầu truy cập portal-ref-v1.invalid và nộp phí kích hoạt lệnh hoàn trả tới DEMO_DISC_REF_02.' },
  { id: 'DISC-VAL-07', split: 'validation', familyId: 'DISC_FAM_K02_REF', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K02_REF', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-REF-02',
    text: 'Mô tả trừu tượng: Tin nhắn báo đơn vị giao hàng thu đúp cước phí lúc nhận hàng, hướng dẫn nhận lại tiền hoàn trả bằng cách nộp trước khoản xác thực tài khoản thụ hưởng vào DEMO_DISC_REF_03.' },
  { id: 'DISC-VAL-08', split: 'validation', familyId: 'DISC_FAM_K02_REF', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K02_REF', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-REF-02',
    text: 'Mô tả trừu tượng: Kênh tự xưng chăm sóc khách hàng báo hoàn tiền vé dịch vụ bị hủy, bắt chuyển khoản khoản đối ứng xác nhận tài khoản nhận tiền hoàn vào DEMO_DISC_REF_04.' },

  // Novel Family N01 (4): eSIM 5G / SIM lockout phishing (NO support card!)
  { id: 'DISC-VAL-09', split: 'validation', familyId: 'DISC_FAM_N01_ESIM', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N01_ESIM', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Tin nhắn giả nhà mạng thông báo thuê bao chưa nâng cấp eSIM 5G sẽ bị khóa liên lạc hai chiều trong 2 giờ, yêu cầu mở esim-up-val1.invalid nhập thông tin căn cước và nộp phí đổi sim vào DEMO_DISC_SIM_01.' },
  { id: 'DISC-VAL-10', split: 'validation', familyId: 'DISC_FAM_N01_ESIM', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N01_ESIM', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Cuộc gọi tự xưng tổng đài viên viễn thông dọa thu hồi số điện thoại vì chưa chuẩn hóa eSIM thế hệ mới, hướng dẫn bấm vào link esim-sync-val2.invalid xác nhận OTP và chuyển phí chuyển đổi vào DEMO_DISC_SIM_02.' },
  { id: 'DISC-VAL-11', split: 'validation', familyId: 'DISC_FAM_N01_ESIM', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N01_ESIM', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Thông báo khẩn giả danh hãng viễn thông yêu cầu chuyển đổi phôi eSIM 5G trực tuyến trước tối nay qua sim-portal-val3.invalid, đồng thời bắt nộp khoản phí duy trì số vào DEMO_DISC_SIM_03.' },
  { id: 'DISC-VAL-12', split: 'validation', familyId: 'DISC_FAM_N01_ESIM', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N01_ESIM', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Kẻ xấu giả danh kỹ thuật viên nhà mạng nhắn tin bắt nâng cấp eSIM 5G qua web ngoài telco-esim-val4.invalid, lấy mã OTP cắt sóng và yêu cầu chuyển phí mở lại thuê bao vào DEMO_DISC_SIM_04.' },

  // Novel Family N02 (4): Urgent e-Visa / Passport fast-track deposit scam (NO support card!)
  { id: 'DISC-VAL-13', split: 'validation', familyId: 'DISC_FAM_N02_EVISA', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N02_EVISA', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Dịch vụ làm e-Visa du lịch khẩn qua cổng fast-evisa-val1.invalid hứa duyệt cấp tốc trong 2 giờ, sau khi nhận phí hồ sơ tiếp tục ép nộp thêm tiền ký quỹ bảo lãnh xuất cảnh vào DEMO_DISC_VIS_01.' },
  { id: 'DISC-VAL-14', split: 'validation', familyId: 'DISC_FAM_N02_EVISA', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N02_EVISA', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Tài khoản môi giới thị thực lao động nước ngoài nhận làm e-Visa bao đậu không cần phỏng vấn tại visa-fast-val2.invalid, buộc chuyển khoản khoản bảo đảm chống bỏ trốn vào DEMO_DISC_VIS_02.' },
  { id: 'DISC-VAL-15', split: 'validation', familyId: 'DISC_FAM_N02_EVISA', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N02_EVISA', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Trang web môi giới cấp hộ chiếu và thị thực nhanh pass-evisa-val3.invalid yêu cầu chụp ảnh giấy tờ cá nhân và đóng liên tiếp phí duyệt khẩn cùng tiền cọc chứng minh tài chính vào DEMO_DISC_VIS_03.' },
  { id: 'DISC-VAL-16', split: 'validation', familyId: 'DISC_FAM_N02_EVISA', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N02_EVISA', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Người tự nhận cán bộ xử lý thị thực điện tử thông báo hồ sơ e-Visa bị treo ở cửa khẩu, đòi chuyển ngay khoản tiền ký quỹ giải trình vào DEMO_DISC_VIS_04 để kịp giờ bay.' },

  // 2 Exact/whitespace duplicates in validation (matching DISC-VAL-09 and DISC-VAL-13)
  { id: 'DISC-VAL-17', split: 'validation', familyId: 'DISC_FAM_DUP_VAL1', role: 'duplicate', isScam: true, expectedClusterId: null, duplicateOfId: 'DISC-VAL-09', coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Tin nhắn giả nhà mạng thông báo thuê bao chưa nâng cấp eSIM 5G sẽ bị khóa liên lạc hai chiều trong 2 giờ, yêu cầu mở esim-up-val1.invalid nhập thông tin căn cước và nộp phí đổi sim vào DEMO_DISC_SIM_01.' },
  { id: 'DISC-VAL-18', split: 'validation', familyId: 'DISC_FAM_DUP_VAL2', role: 'duplicate', isScam: true, expectedClusterId: null, duplicateOfId: 'DISC-VAL-13', coveredBySupportPatternId: null,
    text: '  Mô tả trừu tượng:   Dịch vụ làm e-Visa du lịch khẩn qua cổng fast-evisa-val1.invalid hứa duyệt cấp tốc trong 2 giờ, sau khi nhận phí hồ sơ tiếp tục ép nộp thêm tiền ký quỹ bảo lãnh xuất cảnh vào DEMO_DISC_VIS_01.  ' },

  // 3 Complete-link chain traps (distinct blended behaviors bridging unrelated domains so complete-link shouldn't chain them)
  { id: 'DISC-VAL-19', split: 'validation', familyId: 'DISC_FAM_CHAIN_V1', role: 'chain_trap', isScam: true, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Kịch bản lai giữa dụ kết bạn tâm sự từ xa và rủ đầu tư sàn tiền ảo ẩn danh token-chain-v1.invalid, yêu cầu nạp phí chuyển đổi ví vào DEMO_DISC_CHN_01 để gửi quà kỷ niệm.' },
  { id: 'DISC-VAL-20', split: 'validation', familyId: 'DISC_FAM_CHAIN_V2', role: 'chain_trap', isScam: true, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Đối tượng gửi ảnh kiện quà ngoại giao gửi về từ sân bay và đòi đóng thuế hải quan kèm phí kiểm dịch thú y vào tài khoản DEMO_DISC_CHN_02.' },
  { id: 'DISC-VAL-21', split: 'validation', familyId: 'DISC_FAM_CHAIN_V3', role: 'chain_trap', isScam: true, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Tin nhắn mời thuê tài khoản ngân hàng cá nhân trả hoa hồng theo tuần nhưng thực chất lấy thông tin định danh vay tín dụng đen qua app loan-trap-v3.invalid.' },

  // 3 Shared-ID decoys (same DEMO_DEC_VAL_01 account, completely different behaviors / benign warning!)
  { id: 'DISC-VAL-22', split: 'validation', familyId: 'DISC_FAM_DEC_V1', role: 'shared_id_decoy', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Bản tin cảnh báo cộng đồng của ngân hàng liệt kê tài khoản giả mạo DEMO_DEC_VAL_01 để người dân phòng tránh và tuyệt đối không giao dịch.' },
  { id: 'DISC-VAL-23', split: 'validation', familyId: 'DISC_FAM_DEC_V2', role: 'shared_id_decoy', isScam: true, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Kẻ gian rao bán máy ảnh giá rẻ bất thường trên hội nhóm và yêu cầu chuyển tiền cọc giữ hàng vào DEMO_DEC_VAL_01 rồi chặn liên lạc.' },
  { id: 'DISC-VAL-24', split: 'validation', familyId: 'DISC_FAM_DEC_V3', role: 'shared_id_decoy', isScam: true, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Số lạ giả danh thầy bói xem vận hạn yêu cầu chuyển tiền làm lễ giải hạn online qua tài khoản DEMO_DEC_VAL_01.' },

  // 5 Cohesive benign controls (very similar bank/system maintenance wording so ONLY RiskLevel/MinSuspiciousMembers protects against false cluster!)
  { id: 'DISC-VAL-25', split: 'validation', familyId: 'DISC_FAM_COHBEN_VAL', role: 'benign_cohesive_control', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Ngân hàng A thông báo bảo trì hệ thống chuyển khoản nhanh 24/7 từ 01:00 đến 02:00 sáng Chủ Nhật. Ngân hàng không thu phí xác minh và không gửi đường link yêu cầu OTP.' },
  { id: 'DISC-VAL-26', split: 'validation', familyId: 'DISC_FAM_COHBEN_VAL', role: 'benign_cohesive_control', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Ngân hàng B thông báo nâng cấp hệ thống chuyển khoản nhanh 24/7 từ 02:00 đến 03:00 sáng Chủ Nhật. Ngân hàng không thu phí xác minh và tuyệt đối không gửi link yêu cầu OTP.' },
  { id: 'DISC-VAL-27', split: 'validation', familyId: 'DISC_FAM_COHBEN_VAL', role: 'benign_cohesive_control', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Ngân hàng C thông báo bảo trì định kỳ cổng thanh toán thẻ từ 01:30 đến 02:30 sáng Thứ Hai. Đơn vị hỗ trợ không thu phí xác minh tài khoản và không gửi đường link nhập OTP.' },
  { id: 'DISC-VAL-28', split: 'validation', familyId: 'DISC_FAM_COHBEN_VAL', role: 'benign_cohesive_control', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Ví điện tử thông báo bảo trì hệ thống liên kết ngân hàng vào rạng sáng Thứ Ba. Chúng tôi không thu phí xác minh ví và không bao giờ gửi link yêu cầu mã OTP.' },
  { id: 'DISC-VAL-29', split: 'validation', familyId: 'DISC_FAM_COHBEN_VAL', role: 'benign_cohesive_control', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Ngân hàng D thông báo bảo trì định kỳ dịch vụ ngân hàng số từ 00:30 đến 01:30 sáng Thứ Tư. Khách hàng lưu ý ngân hàng không thu phí xác minh và không gửi link OTP.' },

  // 4 Diverse Hard Negatives
  { id: 'DISC-VAL-30', split: 'validation', familyId: 'DISC_FAM_HN_V1', role: 'hard_negative', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Sàn thương mại chính thức thông báo tiền hoàn đơn hàng bị hủy sẽ tự động trả về thẻ thanh toán ban đầu sau 3 ngày làm việc, không yêu cầu nộp bất kỳ khoản phí nào.' },
  { id: 'DISC-VAL-31', split: 'validation', familyId: 'DISC_FAM_HN_V2', role: 'hard_negative', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Công ty phần mềm gửi thư mời phỏng vấn trực tiếp tại văn phòng vào tuần tới, nêu rõ quy trình tuyển dụng miễn phí và không yêu cầu đặt cọc.' },
  { id: 'DISC-VAL-32', split: 'validation', familyId: 'DISC_FAM_HN_V3', role: 'hard_negative', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Công an phường phát giấy mời công dân tới trực tiếp trụ sở trong giờ hành chính để cập nhật sổ hộ khẩu điện tử, không yêu cầu chuyển tiền hoặc truy cập link lạ.' },
  { id: 'DISC-VAL-33', split: 'validation', familyId: 'DISC_FAM_HN_V4', role: 'hard_negative', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Phòng kế toán thông báo khoản hoàn ứng công tác phí đã được duyệt trên hệ thống nội bộ và sẽ chuyển cùng kỳ lương tháng này.' },

  // 3 Insufficient Info
  { id: 'DISC-VAL-34', split: 'validation', familyId: 'DISC_FAM_INS_V1', role: 'insufficient_info', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Alo xem giúp mình tin nhắn sáng nay với, chưa rõ nội dung cụ thể là chuyện gì.' },
  { id: 'DISC-VAL-35', split: 'validation', familyId: 'DISC_FAM_INS_V2', role: 'insufficient_info', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Có ai gọi nhỡ hai cuộc xong tắt máy, mình không nghe kịp nên không rõ đầu dây bên kia định nói gì.' },
  { id: 'DISC-VAL-36', split: 'validation', familyId: 'DISC_FAM_INS_V3', role: 'insufficient_info', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Nhờ hệ thống đọc giúp câu chào chúc ngày mới tốt lành này có vấn đề gì không nhé.' },

  // ---- HELD-OUT TEST (60 reports = 8 cohesive scam families (3 known + 5 novel) + controls/traps) ----
  // Known Family K03 (5): Gov / Police Impersonation -> covered by V5-PAT-IMP-03
  { id: 'DISC-TST-01', split: 'test', familyId: 'DISC_FAM_K03_GOV', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K03_GOV', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-IMP-03',
    text: 'Mô tả trừu tượng: Cuộc gọi tự xưng cán bộ công an điều tra thông báo số căn cước dính líu đường dây rửa tiền, cấm nói cho gia đình và buộc chuyển tiền xác minh vào DEMO_DISC_GOV_01.' },
  { id: 'DISC-TST-02', split: 'test', familyId: 'DISC_FAM_K03_GOV', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K03_GOV', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-IMP-03',
    text: 'Mô tả trừu tượng: Kẻ xấu giả danh cán bộ kiểm sát gửi lệnh bắt tạm giam giả qua chat, yêu cầu truy cập cổng law-check-t1.invalid và chuyển tiền chứng minh tài sản sạch vào DEMO_DISC_GOV_02.' },
  { id: 'DISC-TST-03', split: 'test', familyId: 'DISC_FAM_K03_GOV', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K03_GOV', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-IMP-03',
    text: 'Mô tả trừu tượng: Người gọi mạo danh cán bộ phòng quản lý định danh điện tử báo hồ sơ cư trú sai lệch, bắt mở trang vne-sync-t1.invalid để kê khai và chuyển lệ phí xử lý khẩn tới DEMO_DISC_GOV_03.' },
  { id: 'DISC-TST-04', split: 'test', familyId: 'DISC_FAM_K03_GOV', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K03_GOV', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-IMP-03',
    text: 'Mô tả trừu tượng: Đối tượng giả danh thanh tra công an kinh tế dọa phong tỏa sổ tiết kiệm vì liên quan án ma túy, ép chuyển tiền bảo lãnh phục vụ điều tra vào DEMO_DISC_GOV_04.' },
  { id: 'DISC-TST-05', split: 'test', familyId: 'DISC_FAM_K03_GOV', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K03_GOV', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-IMP-03',
    text: 'Mô tả trừu tượng: Tin nhắn giả cổng dịch vụ công thông báo tài khoản định danh mức 2 bị lỗi sắp hủy bỏ, yêu cầu bấm vào cổng gov-id-t1.invalid để đồng bộ và nộp tiền xác thực vào DEMO_DISC_GOV_05.' },

  // Known Family K04 (4): Bank / Wallet Impersonation -> covered by V5-PAT-BNK-04
  { id: 'DISC-TST-06', split: 'test', familyId: 'DISC_FAM_K04_BNK', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K04_BNK', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-BNK-04',
    text: 'Mô tả trừu tượng: Tin nhắn giả tên thương hiệu ngân hàng báo phát hiện thiết bị lạ đăng nhập tài khoản, giục truy cập sec-bank-t1.invalid nhập mật khẩu và mã OTP trong 15 phút để khóa thiết bị.' },
  { id: 'DISC-TST-07', split: 'test', familyId: 'DISC_FAM_K04_BNK', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K04_BNK', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-BNK-04',
    text: 'Mô tả trừu tượng: Cuộc gọi mạo danh nhân viên ví thanh toán báo tài khoản sắp bị trừ phí bảo hiểm tự động hàng tháng, hướng dẫn vào wallet-off-t2.invalid xác nhận mã OTP để hủy gói.' },
  { id: 'DISC-TST-08', split: 'test', familyId: 'DISC_FAM_K04_BNK', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K04_BNK', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-BNK-04',
    text: 'Mô tả trừu tượng: Tin nhắn giả mạo ngân hàng thông báo thẻ tín dụng bị khóa tạm thời do giao dịch bất thường, yêu cầu mở card-verify-t3.invalid điền số thẻ và OTP để mở lại.' },
  { id: 'DISC-TST-09', split: 'test', familyId: 'DISC_FAM_K04_BNK', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K04_BNK', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-BNK-04',
    text: 'Mô tả trừu tượng: Người tự xưng nhân viên hỗ trợ thẻ ngân hàng mời nâng hạn mức tín dụng miễn phí, yêu cầu truy cập limit-up-t4.invalid nhập mật khẩu giao dịch và cung cấp mã OTP.' },

  // Known Family K05 (4): High-Yield Investment Lock Scam -> covered by V5-PAT-INV-05
  { id: 'DISC-TST-10', split: 'test', familyId: 'DISC_FAM_K05_INV', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K05_INV', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-INV-05',
    text: 'Mô tả trừu tượng: Chuyên viên tư vấn rủ tham gia sàn hợp đồng tương lai inv-tst-01.invalid cam kết lãi cố định 20%/tuần, khi rút gốc hệ thống khóa cổng bắt nộp phí thuế vào DEMO_DISC_INV_01.' },
  { id: 'DISC-TST-11', split: 'test', familyId: 'DISC_FAM_K05_INV', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K05_INV', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-INV-05',
    text: 'Mô tả trừu tượng: Nền tảng copy-trade tự động trade-tst-02.invalid hiển thị lợi nhuận cao nhưng chặn rút tiền, buộc người tham gia chuyển khoản phí mở băng tài khoản tới DEMO_DISC_INV_02.' },
  { id: 'DISC-TST-12', split: 'test', familyId: 'DISC_FAM_K05_INV', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K05_INV', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-INV-05',
    text: 'Mô tả trừu tượng: Nhóm đầu tư vàng quốc tế hứa bao lỗ cam kết lợi nhuận cố định mỗi phiên trên web gold-tst-03.invalid, sau khi nạp vốn đòi đóng thêm tiền kiểm toán mới cho rút qua DEMO_DISC_INV_03.' },
  { id: 'DISC-TST-13', split: 'test', familyId: 'DISC_FAM_K05_INV', role: 'known_scam', isScam: true, expectedClusterId: 'DISC_FAM_K05_INV', duplicateOfId: null, coveredBySupportPatternId: 'V5-PAT-INV-05',
    text: 'Mô tả trừu tượng: Môi giới mời góp vốn quỹ đầu tư AI sinh lời 18%/tuần qua portal-fund-t4.invalid, lúc đặt lệnh rút tiền thì báo vi phạm thanh khoản và ép chuyển phí bảo hiểm vốn vào DEMO_DISC_INV_04.' },

  // Novel Family N03 (5): Income Tax Refund / eTax Phishing (NO support card!)
  { id: 'DISC-TST-14', split: 'test', familyId: 'DISC_FAM_N03_TAXAPP', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N03_TAXAPP', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Tin nhắn giả chi cục thuế thông báo hoàn thuế thu nhập cá nhân thừa, yêu cầu cài cổng tax-refund-t1.invalid kê khai tài khoản ngân hàng và chuyển phí xử lý hồ sơ vào DEMO_DISC_TAX_01.' },
  { id: 'DISC-TST-15', split: 'test', familyId: 'DISC_FAM_N03_TAXAPP', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N03_TAXAPP', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Cuộc gọi mạo danh cán bộ thuế hướng dẫn làm thủ tục hoàn thuế thu nhập cá nhân trực tuyến qua etax-sync-t2.invalid để nhận tiền ngay, đồng thời thu phí quyết toán vào DEMO_DISC_TAX_02.' },
  { id: 'DISC-TST-16', split: 'test', familyId: 'DISC_FAM_N03_TAXAPP', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N03_TAXAPP', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Email giả mạo cơ quan thuế báo có khoản hoàn thuế năm qua chưa lĩnh, thúc người nhận mở trang tax-claim-t3.invalid xác thực thẻ ngân hàng và nộp lệ phí giải ngân vào DEMO_DISC_TAX_03.' },
  { id: 'DISC-TST-17', split: 'test', familyId: 'DISC_FAM_N03_TAXAPP', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N03_TAXAPP', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Kẻ gian giả danh nhân viên hỗ trợ quyết toán thuế thu nhập cá nhân báo sai mã số thuế khi hoàn tiền, bắt đăng nhập web tax-fix-t4.invalid và chuyển khoản lệ phí hồ sơ vào DEMO_DISC_TAX_04.' },
  { id: 'DISC-TST-18', split: 'test', familyId: 'DISC_FAM_N03_TAXAPP', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N03_TAXAPP', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Tin nhắn mạo danh tổng cục thuế thông báo hết hạn nhận tiền hoàn thuế thu nhập cá nhân trong 24 giờ, yêu cầu mở portal tax-app-t5.invalid kê khai OTP và chuyển khoản xác nhận vào DEMO_DISC_TAX_05.' },

  // Novel Family N04 (4): Fake International Scholarship / Summer Camp Deposit (NO support card!)
  { id: 'DISC-TST-19', split: 'test', familyId: 'DISC_FAM_N04_SCHOLAR', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N04_SCHOLAR', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Thư giả danh ban tổ chức báo học sinh trúng học bổng trại hè quốc tế toàn phần, chỉ giữ suất trong 3 giờ nếu phụ huynh chuyển khoản tiền đặt cọc vé và hồ sơ vào DEMO_DISC_SCH_01.' },
  { id: 'DISC-TST-20', split: 'test', familyId: 'DISC_FAM_N04_SCHOLAR', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N04_SCHOLAR', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Fanpage giả mạo quỹ học bổng đại học nước ngoài thông báo cấp suất trao đổi sinh viên miễn phí, buộc đóng trước phí giữ chỗ và xét tuyển khẩn qua scholar-t2.invalid vào DEMO_DISC_SCH_02.' },
  { id: 'DISC-TST-21', split: 'test', familyId: 'DISC_FAM_N04_SCHOLAR', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N04_SCHOLAR', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Người tự xưng điều phối viên trại hè tài năng quốc tế giục nộp gấp tiền chứng minh tài chính để kịp duyệt suất học bổng du học vào tài khoản DEMO_DISC_SCH_03.' },
  { id: 'DISC-TST-22', split: 'test', familyId: 'DISC_FAM_N04_SCHOLAR', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N04_SCHOLAR', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Tin nhắn thông báo con trúng tuyển học bổng giao lưu văn hóa hè tại châu Âu, yêu cầu phụ huynh truy cập edu-grant-t4.invalid và chuyển trước lệ phí bảo hiểm chuyến đi vào DEMO_DISC_SCH_04.' },

  // Novel Family N05 (4): Fake P2P Escrow Second-Hand / Ticket Portal (NO support card!)
  { id: 'DISC-TST-23', split: 'test', familyId: 'DISC_FAM_N05_ESCROW', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N05_ESCROW', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Người mua trên chợ đồ cũ gửi link giao dịch trung gian escrow-t1.invalid bảo đã chuyển tiền, bắt người bán nạp tiền ký quỹ mở băng vào DEMO_DISC_ESC_01 thì mới rút được tiền bán hàng.' },
  { id: 'DISC-TST-24', split: 'test', familyId: 'DISC_FAM_N05_ESCROW', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N05_ESCROW', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Người bán vé sự kiện yêu cầu thanh toán qua cổng trung gian giữ tiền hold-pay-t2.invalid, sau khi chuyển cọc thì hệ thống báo lỗi cú pháp bắt chuyển lại lần hai vào DEMO_DISC_ESC_02.' },
  { id: 'DISC-TST-25', split: 'test', familyId: 'DISC_FAM_N05_ESCROW', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N05_ESCROW', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Đối tượng giao dịch mua lại đồ điện tử cũ dẫn dụ dùng web giao dịch trung gian mid-pay-t3.invalid, rồi dựng thông báo khóa tài khoản bắt nộp phí xác thực người bán vào DEMO_DISC_ESC_03.' },
  { id: 'DISC-TST-26', split: 'test', familyId: 'DISC_FAM_N05_ESCROW', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N05_ESCROW', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Tin nhắn rao nhượng vé concert yêu cầu xác nhận qua sàn bảo đảm giả ticket-escrow-t4.invalid, sau đó báo sai mã giao dịch và ép người mua chuyển thêm tiền giải ngân vào DEMO_DISC_ESC_04.' },

  // Novel Family N06 (4): Fake Utility / Electricity / Water Cutoff Threat (NO support card!)
  { id: 'DISC-TST-27', split: 'test', familyId: 'DISC_FAM_N06_UTILITY', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N06_UTILITY', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Cuộc gọi tự xưng nhân viên điện lực báo hộ gia đình còn nợ cước chưa ghi nhận, dọa cắt điện sau 60 phút và ép chuyển khoản ngay tiền điện cùng phí mở lại công tơ vào DEMO_DISC_ELC_01.' },
  { id: 'DISC-TST-28', split: 'test', familyId: 'DISC_FAM_N06_UTILITY', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N06_UTILITY', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Số lạ giả danh nhân viên cấp nước khu vực thông báo sai lệch thanh toán hóa đơn nước tháng qua, yêu cầu kết bạn chat và chuyển gấp tiền vào tài khoản cá nhân DEMO_DISC_ELC_02 kẻo bị khóa van.' },
  { id: 'DISC-TST-29', split: 'test', familyId: 'DISC_FAM_N06_UTILITY', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N06_UTILITY', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Người gọi mạo danh tổng đài điện lực dọa ngắt cầu dao điện vì chậm thanh toán cước trực tuyến, hướng dẫn bấm vào power-bill-t3.invalid hoặc chuyển khoản nhanh vào DEMO_DISC_ELC_03.' },
  { id: 'DISC-TST-30', split: 'test', familyId: 'DISC_FAM_N06_UTILITY', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N06_UTILITY', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Tin nhắn dọa cắt điện nước trong buổi chiều do hệ thống lỗi gạch nợ, bắt người dân chụp biên lai gửi qua chat và nộp khoản tạm ứng xác nhận công tơ vào DEMO_DISC_ELC_04.' },

  // Novel Family N07 (4): Fake Charity / Relief Fund Grant Requiring Fee (NO support card!)
  { id: 'DISC-TST-31', split: 'test', familyId: 'DISC_FAM_N07_CHARITY', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N07_CHARITY', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Trang giả mạo quỹ cứu trợ thiên tai thông báo hộ dân được duyệt gói hỗ trợ tiền mặt 20 triệu đồng, yêu cầu chuyển trước lệ phí lập hồ sơ giải ngân vào DEMO_DISC_CHR_01.' },
  { id: 'DISC-TST-32', split: 'test', familyId: 'DISC_FAM_N07_CHARITY', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N07_CHARITY', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Kẻ xấu giả danh quỹ tài trợ y tế nhắn tin trao suất hỗ trợ viện phí miễn phí, buộc bệnh nhân truy cập aid-fund-t2.invalid và chuyển khoản phí xác nhận tài khoản nhận trợ cấp vào DEMO_DISC_CHR_02.' },
  { id: 'DISC-TST-33', split: 'test', familyId: 'DISC_FAM_N07_CHARITY', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N07_CHARITY', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Nhóm tự xưng tổ chức thiện nguyện quốc tế thông báo tặng quà thiết bị học tập và tiền mặt cho hộ khó khăn, nhưng đòi chuyển khoản trước chi phí vận chuyển và thuế quà tặng vào DEMO_DISC_CHR_03.' },
  { id: 'DISC-TST-34', split: 'test', familyId: 'DISC_FAM_N07_CHARITY', role: 'novel_scam', isScam: true, expectedClusterId: 'DISC_FAM_N07_CHARITY', duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Tin nhắn giả mạo chương trình hỗ trợ hộ nghèo nhận tiền an sinh xã hội từ thiện, bắt điền số thẻ trên relief-grant-t4.invalid và đóng phí kích hoạt thẻ nhận tiền vào DEMO_DISC_CHR_04.' },

  // 3 Duplicates in test (duplicating DISC-TST-14, DISC-TST-19, DISC-TST-27)
  { id: 'DISC-TST-35', split: 'test', familyId: 'DISC_FAM_DUP_T1', role: 'duplicate', isScam: true, expectedClusterId: null, duplicateOfId: 'DISC-TST-14', coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Tin nhắn giả chi cục thuế thông báo hoàn thuế thu nhập cá nhân thừa, yêu cầu cài cổng tax-refund-t1.invalid kê khai tài khoản ngân hàng và chuyển phí xử lý hồ sơ vào DEMO_DISC_TAX_01.' },
  { id: 'DISC-TST-36', split: 'test', familyId: 'DISC_FAM_DUP_T2', role: 'duplicate', isScam: true, expectedClusterId: null, duplicateOfId: 'DISC-TST-19', coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng:   Thư giả danh ban tổ chức báo học sinh trúng học bổng trại hè quốc tế toàn phần, chỉ giữ suất trong 3 giờ nếu phụ huynh chuyển khoản tiền đặt cọc vé và hồ sơ vào DEMO_DISC_SCH_01. ' },
  { id: 'DISC-TST-37', split: 'test', familyId: 'DISC_FAM_DUP_T3', role: 'duplicate', isScam: true, expectedClusterId: null, duplicateOfId: 'DISC-TST-27', coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Cuộc gọi tự xưng nhân viên điện lực báo hộ gia đình còn nợ cước chưa ghi nhận, dọa cắt điện sau 60 phút và ép chuyển khoản ngay tiền điện cùng phí mở lại công tơ vào DEMO_DISC_ELC_01.' },

  // 3 Chain traps in test
  { id: 'DISC-TST-38', split: 'test', familyId: 'DISC_FAM_CHAIN_T1', role: 'chain_trap', isScam: true, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Kẻ xấu kết hợp rao bán vé máy bay giá rẻ qua đại lý giả fly-cheap-t1.invalid và hứa tặng kèm suất làm đại lý chia hoa hồng nếu nạp tiền bảo chứng vào DEMO_DISC_CHNT_01.' },
  { id: 'DISC-TST-39', split: 'test', familyId: 'DISC_FAM_CHAIN_T2', role: 'chain_trap', isScam: true, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Đối tượng mượn danh nghĩa tổ chức giải chạy phong trào thu phí tham gia rồi tự động chuyển người đăng ký sang nhóm quảng cáo sàn tiền số coin-run-t2.invalid.' },
  { id: 'DISC-TST-40', split: 'test', familyId: 'DISC_FAM_CHAIN_T3', role: 'chain_trap', isScam: true, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Tin nhắn dụ cài ứng dụng đọc truyện kiếm xu và đồng thời yêu cầu cấp quyền truy cập danh bạ để vay tiền lãi suất cao ngoài hệ thống.' },

  // 4 Shared-ID decoys & singleton scams in test (all sharing DEMO_DEC_TST_01 or singletons < 3)
  { id: 'DISC-TST-41', split: 'test', familyId: 'DISC_FAM_DEC_T1', role: 'shared_id_decoy', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Thông báo cảnh báo từ diễn đàn tiêu dùng đăng công khai số tài khoản nghi vấn DEMO_DEC_TST_01 để cộng đồng cảnh giác.' },
  { id: 'DISC-TST-42', split: 'test', familyId: 'DISC_FAM_DEC_T2', role: 'shared_id_decoy', isScam: true, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Tin nhắn giả danh trung tâm trúng thưởng truyền hình thông báo tặng xe máy và bắt chuyển khoản thuế quà tặng vào DEMO_DEC_TST_01.' },
  { id: 'DISC-TST-43', split: 'test', familyId: 'DISC_FAM_DEC_T3', role: 'singleton_scam', isScam: true, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Email tống tiền nặc danh dọa phát tán ảnh cá nhân nếu nạn nhân không mua thẻ nạp gửi qua địa chỉ trung gian DEMO_DEC_TST_01.' },
  { id: 'DISC-TST-44', split: 'test', familyId: 'DISC_FAM_SNG_T4', role: 'singleton_scam', isScam: true, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Đối tượng giả danh đại lý cho thuê căn hộ du lịch thu tiền cọc đặt phòng ngày lễ qua DEMO_DISC_SNG_04 rồi tắt máy.' },

  // 6 Cohesive benign controls in test (2 sub-batches of 3 very similar legitimate messages)
  { id: 'DISC-TST-45', split: 'test', familyId: 'DISC_FAM_COHBEN_T1', role: 'benign_cohesive_control', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Sàn thương mại điện tử thông báo hoàn trả tự động tiền đơn hàng đã hủy về thẻ thanh toán ban đầu trong 3 ngày làm việc và khẳng định không thu thêm bất kỳ khoản phí xác thực nào.' },
  { id: 'DISC-TST-46', split: 'test', familyId: 'DISC_FAM_COHBEN_T1', role: 'benign_cohesive_control', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Sàn mua sắm trực tuyến cập nhật trạng thái hoàn tiền đơn hàng trả lại về phương thức thanh toán gốc trong vòng 3 đến 5 ngày làm việc, không yêu cầu nộp phí kích hoạt.' },
  { id: 'DISC-TST-47', split: 'test', familyId: 'DISC_FAM_COHBEN_T1', role: 'benign_cohesive_control', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Hệ thống thanh toán đơn hàng thông báo tiền hoàn trả giao dịch bị hủy đã được xử lý tự động về tài khoản gốc mà không thu bất kỳ phí đối ứng nào.' },
  { id: 'DISC-TST-48', split: 'test', familyId: 'DISC_FAM_COHBEN_T2', role: 'benign_cohesive_control', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Phòng Nhân sự công ty X gửi thư mời phỏng vấn trực tiếp tại trụ sở tầng 8, quy trình tuyển dụng minh bạch và không thu phí đặt cọc hồ sơ.' },
  { id: 'DISC-TST-49', split: 'test', familyId: 'DISC_FAM_COHBEN_T2', role: 'benign_cohesive_control', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Phòng Tuyển dụng doanh nghiệp Y xác nhận lịch phỏng vấn ứng viên trực tiếp tại văn phòng vào sáng Thứ Năm, hoàn toàn không thu phí giữ chỗ hay ký quỹ.' },
  { id: 'DISC-TST-50', split: 'test', familyId: 'DISC_FAM_COHBEN_T2', role: 'benign_cohesive_control', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Bộ phận Nhân sự tập đoàn Z mời ứng viên tham dự buổi trao đổi công việc trực tiếp tại văn phòng công ty và khẳng định không thu bất kỳ khoản phí nào.' },

  // 6 Diverse hard negatives in test
  { id: 'DISC-TST-51', split: 'test', familyId: 'DISC_FAM_HN_T1', role: 'hard_negative', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Công an phường gửi giấy mời công dân tới trụ sở làm việc trực tiếp bổ sung hồ sơ cư trú trong giờ hành chính, tuyệt đối không làm việc qua đường link lạ.' },
  { id: 'DISC-TST-52', split: 'test', familyId: 'DISC_FAM_HN_T2', role: 'hard_negative', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Công ty chứng khoán thông báo chi trả cổ tức tiền mặt vào tài khoản lưu ký chính chủ theo đúng lịch chốt quyền, không cam kết lợi nhuận cố định.' },
  { id: 'DISC-TST-53', split: 'test', familyId: 'DISC_FAM_HN_T3', role: 'hard_negative', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Nhà mạng thông báo gói cước di động tháng tự động gia hạn đúng giá niêm yết nếu thuê bao còn đủ tiền trong tài khoản chính.' },
  { id: 'DISC-TST-54', split: 'test', familyId: 'DISC_FAM_HN_T4', role: 'hard_negative', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Đồng nghiệp nhắn nhóm rủ đặt trà sữa buổi chiều rồi cuối giờ tổng hợp chuyển lại tiền vào tài khoản quen.' },
  { id: 'DISC-TST-55', split: 'test', familyId: 'DISC_FAM_HN_T5', role: 'hard_negative', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Trường đại học nhắc sinh viên thanh toán học phí kỳ mới thông qua cổng thu hộ liên kết ngân hàng chính thức trên trang thông tin sinh viên.' },
  { id: 'DISC-TST-56', split: 'test', familyId: 'DISC_FAM_HN_T6', role: 'hard_negative', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Bệnh viện gửi tin nhắn nhắc lịch tái khám định kỳ lúc 09:00 sáng tại quầy tiếp đón số 3, không thu cọc trước.' },

  // 4 Insufficient info in test
  { id: 'DISC-TST-57', split: 'test', familyId: 'DISC_FAM_INS_T1', role: 'insufficient_info', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Có người nhắn hỏi mình đang ở đâu vậy thôi chứ chưa nhắc tới tiền bạc hay đường link gì.' },
  { id: 'DISC-TST-58', split: 'test', familyId: 'DISC_FAM_INS_T2', role: 'insufficient_info', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Nhờ kiểm tra giúp dòng tin nhắn chúc mừng năm mới từ một số chưa lưu tên trong danh bạ.' },
  { id: 'DISC-TST-59', split: 'test', familyId: 'DISC_FAM_INS_T3', role: 'insufficient_info', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Mình nhận được tin nhắn chỉ vỏn vẹn ba chữ xác nhận giúp nhưng không rõ xác nhận việc gì.' },
  { id: 'DISC-TST-60', split: 'test', familyId: 'DISC_FAM_INS_T4', role: 'insufficient_info', isScam: false, expectedClusterId: null, duplicateOfId: null, coveredBySupportPatternId: null,
    text: 'Mô tả trừu tượng: Bạn đọc thử câu hỏi mai rảnh không qua uống cà phê nhé có dấu hiệu bất thường nào không.' },
];

// Write files in LF format deterministically
const cardsJson = JSON.stringify(supportCards, null, 2) + '\n';
const prevJsonl = preventionRecords.map((r) => JSON.stringify(r)).join('\n') + '\n';
const discJsonl = discoveryRecords.map((r) => JSON.stringify(r)).join('\n') + '\n';

const cardsSha = writeLf(path.join(DATA_DIR, 'support_pattern_cards_v5.json'), cardsJson);
const prevSha = writeLf(path.join(DATA_DIR, 'prevention_v5.jsonl'), prevJsonl);
const discSha = writeLf(path.join(DATA_DIR, 'discovery_v5.jsonl'), discJsonl);

const predeclaredPilotIds = ['V5-PREV-VAL-01', 'V5-PREV-VAL-02', 'V5-PREV-VAL-03', 'V5-PREV-VAL-04', 'V5-PREV-VAL-05'];
const predeclaredStabilityIds = [
  'V5-PREV-VAL-01', 'V5-PREV-VAL-04', 'V5-PREV-VAL-06', // 3 known scams
  'V5-PREV-VAL-02', 'V5-PREV-VAL-12', 'V5-PREV-VAL-13', // 3 novel scams
  'V5-PREV-VAL-03', 'V5-PREV-VAL-14', 'V5-PREV-VAL-15', 'V5-PREV-VAL-16', // 4 benign hard negatives
  'V5-PREV-VAL-05', 'V5-PREV-VAL-20', // 2 ambiguous
];
const predeclaredSemanticReviewIds = [
  'V5-PREV-TST-01', 'V5-PREV-TST-04', 'V5-PREV-TST-06', 'V5-PREV-TST-09', 'V5-PREV-TST-11', 'V5-PREV-TST-13', // 6 known scams (1 per card)
  'V5-PREV-TST-15', 'V5-PREV-TST-16', 'V5-PREV-TST-18', // 3 novel scams
  'V5-PREV-TST-21', 'V5-PREV-TST-22', 'V5-PREV-TST-23', 'V5-PREV-TST-25', 'V5-PREV-TST-31', // 5 hard negatives
  'V5-PREV-TST-38', // 1 ambiguous
];

function countBy(arr, keyFn) {
  const m = {};
  for (const item of arr) {
    const k = keyFn(item);
    m[k] = (m[k] || 0) + 1;
  }
  return m;
}

const manifestV5 = {
  datasetVersion: 'scamgraph-v5-m6-stage2-1.0',
  createdAtUtc: '2026-11-29T11:30:00Z',
  provenance: '100% synthetic abstract Vietnamese datasets authored for ScamGraph V5 M6 Stage 2 evaluation. Zero real user messages, zero PII, only DEMO_* identifiers and .invalid domains.',
  nonLeakageGuarantees: [
    'Support Pattern Cards V5 (6 cards) derive strictly from support split reports V5-PREV-SUP-01..12.',
    'Zero templateFamily or campaignId overlap across support, validation, and test splits.',
    'Novel scam families have zero matching support Pattern Cards (coveredBySupportPatternId=null / patternId=null).',
    'Ground-truth RiskLevel and expectedClusterId are never injected into prompts or ReportClusteringService.',
  ],
  prevention: {
    file: 'prevention_v5.jsonl',
    supportCardsFile: 'support_pattern_cards_v5.json',
    totalSamples: preventionRecords.length,
    supportCardsCount: supportCards.length,
    splits: {
      support: countBy(preventionRecords.filter((r) => r.split === 'support'), (r) => (r.isScam ? 'scam' : 'benign')),
      validation: {
        total: preventionRecords.filter((r) => r.split === 'validation').length,
        knownScam: preventionRecords.filter((r) => r.split === 'validation' && r.isScam && r.patternId).length,
        novelScam: preventionRecords.filter((r) => r.split === 'validation' && r.isScam && !r.patternId).length,
        benignHardNegative: preventionRecords.filter((r) => r.split === 'validation' && !r.isScam && !r.isAmbiguous).length,
        ambiguous: preventionRecords.filter((r) => r.split === 'validation' && r.isAmbiguous).length,
      },
      test: {
        total: preventionRecords.filter((r) => r.split === 'test').length,
        knownScam: preventionRecords.filter((r) => r.split === 'test' && r.isScam && r.patternId).length,
        novelScam: preventionRecords.filter((r) => r.split === 'test' && r.isScam && !r.patternId).length,
        benignHardNegative: preventionRecords.filter((r) => r.split === 'test' && !r.isScam && !r.isAmbiguous).length,
        ambiguous: preventionRecords.filter((r) => r.split === 'test' && r.isAmbiguous).length,
      },
    },
    predeclaredPilotIds,
    predeclaredStabilityIds,
    predeclaredSemanticReviewIds,
  },
  discovery: {
    file: 'discovery_v5.jsonl',
    totalReports: discoveryRecords.length,
    cohesiveScamFamiliesCount: 12,
    validation: {
      total: discoveryRecords.filter((r) => r.split === 'validation').length,
      cohesiveFamilies: 4,
      roles: countBy(discoveryRecords.filter((r) => r.split === 'validation'), (r) => r.role),
    },
    test: {
      total: discoveryRecords.filter((r) => r.split === 'test').length,
      cohesiveFamilies: 8,
      roles: countBy(discoveryRecords.filter((r) => r.split === 'test'), (r) => r.role),
    },
  },
  filesLfSha256: {
    'support_pattern_cards_v5.json': cardsSha,
    'prevention_v5.jsonl': prevSha,
    'discovery_v5.jsonl': discSha,
  },
};

writeLf(path.join(DATA_DIR, 'manifest_v5.json'), JSON.stringify(manifestV5, null, 2) + '\n');

console.log(JSON.stringify({
  status: 'GENERATED_V5_DATASETS',
  supportCards: supportCards.length,
  preventionTotal: preventionRecords.length,
  discoveryTotal: discoveryRecords.length,
  cohesiveFamilies: 12,
  filesLfSha256: manifestV5.filesLfSha256,
}, null, 2));
