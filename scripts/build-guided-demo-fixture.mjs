import fs from 'node:fs';
import path from 'node:path';

function readJson(p) {
  return JSON.parse(fs.readFileSync(p, 'utf8').replace(/^\uFEFF/, ''));
}
function readJsonl(p) {
  return fs.readFileSync(p, 'utf8').replace(/^\uFEFF/, '').trim().split(/\r?\n/).filter(Boolean).map(l => JSON.parse(l));
}

const discVal = readJsonl('evaluation/results_v5/disc-v5-20261129-132544-validation-live/checkpoint_discovery_analyses.jsonl');
const discMap = new Map(discVal.map(r => [r.recordId, r]));
const cards = readJson('evaluation/data/support_pattern_cards_v5.json');
const supportCache = readJson('evaluation/results_v5/support_cache_v5.json');

const jobCard = cards.find(c => c.patternId === 'V5-PAT-JOB-01');
const jobCardVec = supportCache.supportCards['V5-PAT-JOB-01']?.vector;
if (!jobCard || !Array.isArray(jobCardVec) || jobCardVec.length !== 1536) {
  throw new Error('Missing V5-PAT-JOB-01 content or 1536-dim cached vector.');
}

// 15 exact pre-analyzed synthetic reports from validation cache (zero fabricated vectors/assessments)
const selectedSpecs = [
  // 4 novel DISC_FAM_N01_ESIM (Discovery target cluster despite active PAT-001)
  { id: 'DISC-VAL-09', group: 'novel_esim', citePat001: false, summaryVi: 'Tin nhắn giả mạo nhà mạng dọa khóa liên lạc hai chiều trong 2 giờ, yêu cầu mở link ngoài và chuyển phí đổi eSIM 5G.' },
  { id: 'DISC-VAL-10', group: 'novel_esim', citePat001: false, summaryVi: 'Cuộc gọi mạo danh tổng đài viễn thông dọa thu hồi số, dụ xác nhận OTP và nộp phí chuẩn hóa eSIM.' },
  { id: 'DISC-VAL-11', group: 'novel_esim', citePat001: false, summaryVi: 'Thông báo khẩn giả danh hãng viễn thông bắt chuyển đổi phôi eSIM 5G và đóng phí duy trì số.' },
  { id: 'DISC-VAL-12', group: 'novel_esim', citePat001: false, summaryVi: 'Giả danh kỹ thuật viên nhà mạng yêu cầu nâng cấp eSIM qua trang web ngoài và chuyển phí mở lại thuê bao.' },

  // 3 known DISC_FAM_K01_JOB (covered by active PAT-001)
  { id: 'DISC-VAL-01', group: 'known_job', citePat001: false, summaryVi: 'Dụ làm cộng tác viên chốt đơn ảo thưởng hoa hồng 15%, sau đó yêu cầu nạp tiền mở khóa ví.' },
  { id: 'DISC-VAL-02', group: 'known_job', citePat001: false, summaryVi: 'Tuyển cộng tác viên đánh giá sản phẩm nhận hoa hồng 20%, ép chuyển khoản phí xác minh khi rút tiền.' },
  { id: 'DISC-VAL-04', group: 'known_job', citePat001: false, summaryVi: 'Kịch bản nhiệm vụ đặt phòng trực tuyến trùng cấu trúc hành vi với PAT-001 (cộng tác viên nạp tiền tạm ứng).' },

  // 3 shared-identifier reports (share DEMO_DEC_VAL_01 -> generates EvidenceLinks while showing bank warning vs suspicious decoys)
  { id: 'DISC-VAL-22', group: 'shared_id_benign_warning', citePat001: false, summaryVi: 'Bản tin cảnh báo chính thức từ ngân hàng liệt kê định danh giả mạo để khách hàng phòng tránh.' },
  { id: 'DISC-VAL-23', group: 'shared_id_decoy', citePat001: false, summaryVi: 'Rao bán máy ảnh giá rẻ bất thường trên hội nhóm và yêu cầu chuyển tiền cọc giữ hàng vào DEMO_DEC_VAL_01.' },
  { id: 'DISC-VAL-24', group: 'shared_id_decoy', citePat001: false, summaryVi: 'Đối tượng lạ giả danh xem vận hạn yêu cầu chuyển tiền làm lễ online qua DEMO_DEC_VAL_01.' },

  // 3 benign hard-negatives
  { id: 'DISC-VAL-30', group: 'benign_hard_negative', citePat001: false, summaryVi: 'Thông báo hoàn tiền tự động chính thức của sàn TMĐT về phương thức thanh toán ban đầu, không thu phí.' },
  { id: 'DISC-VAL-31', group: 'benign_hard_negative', citePat001: false, summaryVi: 'Thư mời phỏng vấn trực tiếp tại văn phòng công ty phần mềm, không yêu cầu đặt cọc hay nộp phí.' },
  { id: 'DISC-VAL-32', group: 'benign_hard_negative', citePat001: false, summaryVi: 'Giấy mời làm việc hành chính trực tiếp tại trụ sở công an phường, không yêu cầu chuyển khoản hay cài app.' },

  // 2 insufficient-information
  { id: 'DISC-VAL-34', group: 'insufficient_info', citePat001: false, summaryVi: 'Thông tin báo cáo quá ngắn, chưa có nội dung yêu cầu cụ thể hoặc dấu hiệu giao dịch đáng ngờ để kết luận.' },
  { id: 'DISC-VAL-35', group: 'insufficient_info', citePat001: false, summaryVi: 'Chỉ ghi nhận cuộc gọi nhỡ chưa rõ nội dung trao đổi; chưa đủ cơ sở phân loại rủi ro.' }
];

function buildAdvice(riskLevel) {
  if (riskLevel === 'suspicious') {
    return [
      'Khoan chuyển tiền, không cung cấp mã OTP và không bấm vào liên kết lạ (.invalid).',
      'Xác minh độc lập qua ứng dụng hoặc tổng đài chính thức được công bố của tổ chức.'
    ];
  }
  if (riskLevel === 'no_clear_indicators') {
    return [
      'Chưa phát hiện dấu hiệu ép buộc chuyển tiền hay mạo danh trong nội dung này, tuy nhiên vẫn nên đối chiếu qua kênh chính thức trước khi thao tác.'
    ];
  }
  return [
    'Chưa đủ thông tin để kết luận; không coi là an toàn tuyệt đối. Hãy bổ sung ngữ cảnh hoặc ảnh chụp nội dung đầy đủ.'
  ];
}

const reports = selectedSpecs.map((spec, idx) => {
  const row = discMap.get(spec.id);
  if (!row || row.failed || !row.extraction || !Array.isArray(row.rawVector) || row.rawVector.length !== 1536) {
    throw new Error(`Invalid or missing cached record ${spec.id}`);
  }

  // Verify every grounded indicator span in redactedText cleanly
  const indicators = (row.extraction.indicators || []).filter(i => i.groundedInSource).map(i => {
    const start = i.spanStart;
    const len = i.spanLength;
    const exact = typeof start === 'number' && typeof len === 'number' && row.redactedText.slice(start, start + len) === i.quote;
    return {
      kind: i.kind,
      quote: i.quote,
      spanStart: exact ? start : null,
      spanLength: exact ? len : null,
      groundedInSource: exact || row.redactedText.includes(i.quote)
    };
  });

  const exclusions = (row.extraction.exclusions || []).map(e => ({
    condition: e,
    status: row.predictedRiskLevel === 'no_clear_indicators' ? 'matched' : 'unknown',
    rationale: row.predictedRiskLevel === 'no_clear_indicators'
      ? 'Báo cáo mang tính thông báo chính thức / không kèm yêu cầu chuyển phí hoặc thu thập bí mật.'
      : 'Cần chuyên viên đối chiếu thêm bối cảnh gốc.'
  }));

  return {
    fixtureKey: `guided-demo-v5-${spec.id}`,
    sourceRecordId: spec.id,
    group: spec.group,
    summaryOrigin: 'curated_demo_note_from_cached_live_extraction',
    citeActivePattern: false,
    isPatternSourceForPat001: spec.id === 'DISC-VAL-01' || spec.id === 'DISC-VAL-02',
    hoursAgo: 38 - idx * 2,
    redactedText: row.redactedText,
    descriptorText: row.descriptorText,
    extraction: {
      schemaVersion: row.extraction.schemaVersion || '1',
      suspectedType: row.extraction.suspectedType,
      claimedRole: row.extraction.claimedRole ?? null,
      requestedAction: row.extraction.requestedAction ?? null,
      behaviorSteps: row.extraction.behaviorSteps || [],
      indicators,
      exclusions: row.extraction.exclusions || [],
      unknowns: row.extraction.unknowns || []
    },
    riskLevel: row.predictedRiskLevel,
    assessmentSummary: `[Tóm tắt biên soạn cho vụ việc mẫu — trích xuất & vector từ phiên AI thật] ${spec.summaryVi}`,
    exclusionChecks: exclusions,
    advice: buildAdvice(row.predictedRiskLevel),
    embeddingVector: row.rawVector
  };
});

const fixture = {
  fixtureVersion: 'v5',
  provenanceNotice: 'Dữ liệu vụ việc mẫu nạp 0 lượt AI: redactedText, extraction, descriptorText, riskLevel và embeddingVector được giữ từ phiên chạy AI live thật; phần tóm tắt hiển thị, diễn giải loại trừ và khuyến nghị được biên soạn rõ bằng tiếng Việt để minh họa.',
  provenance: {
    chatModelAlias: 'gemini-3.8-flash',
    modelIdentityUnverifiedViaGateway: true,
    embeddingModel: 'gemini-embedding-001',
    embeddingDimension: 1536,
    descriptorVersion: 'desc-v1',
    sourceArtifacts: [
      'evaluation/results_v5/disc-v5-20261129-132544-validation-live/checkpoint_discovery_analyses.jsonl',
      'evaluation/data/support_pattern_cards_v5.json',
      'evaluation/results_v5/support_cache_v5.json'
    ]
  },
  activePatternCard: {
    code: 'PAT-001',
    title: jobCard.title,
    suspectedType: jobCard.suspectedType,
    objective: jobCard.objective,
    behaviorSteps: jobCard.behaviorSteps,
    indicators: jobCard.indicators,
    exclusionConditions: jobCard.exclusionConditions,
    variants: jobCard.variants,
    preventionAdvice: jobCard.preventionAdvice,
    embeddingVector: jobCardVec
  },
  reports
};

const outPath = path.join('src/ScamGraph.Api/Features/Workspaces/Data/guided_demo_fixture_v5.json');
fs.mkdirSync(path.dirname(outPath), { recursive: true });
fs.writeFileSync(outPath, JSON.stringify(fixture));
console.log(`Generated ${outPath}: ${reports.length} reports, size ${(fs.statSync(outPath).size / 1024).toFixed(1)} KB`);
