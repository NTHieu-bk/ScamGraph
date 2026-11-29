import fs from 'node:fs';
import path from 'node:path';
import { chromium } from '../src/scamgraph-web/node_modules/@playwright/test/index.mjs';

/**
 * M6 Stage 1 Local Docker Hybrid AI End-to-End Acceptance Runner.
 * Usage:
 *   BASE_URL=http://127.0.0.1:8088 OUT_JSON=docs/evidence/m6-stage1-local-docker-e2e.sanitized.json node scripts/reproduce-m6-hybrid-e2e.mjs
 *
 * Uses strictly synthetic [DỮ LIỆU GIẢ LẬP] reports; writes sanitized JSON only (0 secrets, 0 cookies, 0 raw user text).
 */
const BASE_URL = (process.env.BASE_URL || 'http://127.0.0.1:8088').replace(/\/+$/, '');
const SHOT_DIR = path.resolve(process.cwd(), 'docs/screenshots/v5-m6-stage1');
const OUT_JSON = process.env.OUT_JSON || path.resolve(process.cwd(), 'docs/evidence/m6-stage1-local-docker-e2e.sanitized.json');

fs.mkdirSync(SHOT_DIR, { recursive: true });
fs.mkdirSync(path.dirname(OUT_JSON), { recursive: true });

function assert(cond, msg) {
  if (!cond) throw new Error(msg);
}

const reportOut = {
  baseUrl: BASE_URL,
  executedAtUtc: new Date().toISOString(),
  health: {},
  workspaceDisplayId: null,
  session: null,
  protectInitial: {},
  sixReportCohort: [],
  discovery: {},
  workspaceBeforeApprove: {},
  patternLifecycle: {},
  preRevokeVariant: {},
  historicalAfterRevoke: {},
  postRevokeVariant: {},
  screenshots: [],
  errors: [],
};

const liveRes = await fetch(`${BASE_URL}/api/v1/health/live`);
const readyRes = await fetch(`${BASE_URL}/api/v1/health/ready`);
reportOut.health = { liveStatus: liveRes.status, readyStatus: readyRes.status };
assert(liveRes.status === 200 && readyRes.status === 200, `Docker API health check failed: live=${liveRes.status}, ready=${readyRes.status}`);

const browser = await chromium.launch({ channel: 'msedge', headless: true });
const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
const page = await context.newPage();

try {
  // 1. Consumer /protect check with Task-Scam #1 (includes synthetic phone 0901234567 to test redaction)
  await page.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
  await page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 25_000 });

  const sessionSnap = await page.evaluate(async () => {
    const s = await (await fetch('/api/v1/session')).json();
    return { workspaceDisplayId: s.workspaceDisplayId, role: s.role, aiMode: s.aiMode, features: s.features };
  });
  assert(sessionSnap.aiMode === 'live', `Expected live AI mode, got ${sessionSnap.aiMode}`);
  reportOut.workspaceDisplayId = sessionSnap.workspaceDisplayId;
  reportOut.session = sessionSnap;

  await page.getByRole('textbox').fill(
    '[DỮ LIỆU GIẢ LẬP] Thông báo tuyển cộng tác viên làm nhiệm vụ thích video chốt đơn ảo thưởng hoa hồng 15%, liên hệ 0901234567 và chuyển phí kích hoạt vào DEMO_TASK_M6_01 mới cho rút tiền.'
  );
  const consent1 = page.getByRole('checkbox');
  if (!(await consent1.isChecked())) await consent1.check();
  await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();

  await page.locator('h1, h2').filter({ hasText: /Khoan chuyển tiền!|Cần kiểm tra thêm|Chưa thấy dấu hiệu/ }).first().waitFor({ timeout: 90_000 });
  await page.waitForTimeout(400);
  await page.screenshot({ path: path.join(SHOT_DIR, '01-m6-protect-scam1.png'), fullPage: true });
  reportOut.screenshots.push('docs/screenshots/v5-m6-stage1/01-m6-protect-scam1.png');

  const scam1Audit = await page.evaluate(async () => {
    const list = await (await fetch('/api/v1/reports')).json();
    const id = list.items?.[0]?.reportId;
    const detail = await (await fetch(`/api/v1/reports/${id}`)).json();
    const leakedKeys = ['extraction', 'entities', 'similarMatches', 'evidenceLinks', 'normalizedKeyHmac'].filter((k) => k in detail);
    const src = detail.sourceTextRedacted ?? '';
    const quotes = detail.assessment?.matchedIndicators ?? [];
    const allGrounded = quotes.every((q) => typeof q.quote === 'string' && src.includes(q.quote));
    return {
      reportId: id,
      status: detail.status,
      riskLevel: detail.assessment?.riskLevel,
      rawPhoneMasked: !src.includes('0901234567'),
      rawDemoAccPreserved: src.includes('DEMO_TASK_M6_01'),
      indicatorCount: quotes.length,
      allGrounded,
      leakedKeys,
    };
  });
  assert(scam1Audit.status === 'analyzed', `Expected analyzed, got ${scam1Audit.status}`);
  assert(scam1Audit.rawPhoneMasked, 'Raw phone number leaked into sourceTextRedacted');
  assert(scam1Audit.leakedKeys.length === 0, `Leaked analyst keys: ${scam1Audit.leakedKeys.join(',')}`);
  assert(scam1Audit.allGrounded, 'Ungrounded indicator quote found on Protect result');
  reportOut.protectInitial = scam1Audit;

  // 2. Switch to Analyst & submit 5 additional reports via /report (6 total in workspace)
  await page.getByRole('button', { name: /Mở menu chế độ Demo/i }).click();
  await page.getByRole('button', { name: 'Không gian chuyên viên (Demo)' }).click();
  await page.waitForURL(/\/investigation$/, { timeout: 20_000 });

  await page.getByRole('link', { name: 'Tiếp nhận báo cáo' }).click();
  await page.waitForURL(/\/report$/, { timeout: 15_000 });

  const additionalReports = [
    {
      label: 'task_scam_2',
      text: '[DỮ LIỆU GIẢ LẬP] Nhóm Telegram rủ làm nhiệm vụ cộng tác viên đánh giá sản phẩm nhận hoa hồng 20%, khi rút tiền hệ thống báo lỗi bắt nộp phí xác minh tài khoản vào DEMO_TASK_M6_01 mới mở khóa.',
    },
    {
      label: 'task_scam_3',
      text: '[DỮ LIỆU GIẢ LẬP] Tin nhắn mời làm cộng tác viên thương mại điện tử chốt đơn hàng theo cấp, ép đóng phí bảo đảm vào tài khoản DEMO_TASK_M6_02 qua m6-task.invalid để rút vốn.',
    },
    {
      label: 'benign_hard_negative',
      text: '[DỮ LIỆU GIẢ LẬP] Thông báo từ ngân hàng định kỳ: Hệ thống chuyển khoản nhanh 24/7 bảo trì từ 01:00 đến 02:00 sáng Chủ Nhật. Ngân hàng KHÔNG thu phí xác minh tài khoản và tuyệt đối không gửi đường link yêu cầu nhập mã OTP.',
    },
    {
      label: 'insufficient_info',
      text: '[DỮ LIỆU GIẢ LẬP] Alo bạn ơi kiểm tra giúp mình tin nhắn lúc sáng với nhé, mình chưa rõ nội dung cụ thể là gì.',
    },
    {
      label: 'delivery_scam_control',
      text: '[DỮ LIỆU GIẢ LẬP] Tin nhắn giả mạo bưu cục giao hàng báo kiện hàng bị hoàn trả, yêu cầu truy cập m6-delivery.invalid và chuyển trước phí lưu kho vào DEMO_SHIP_M6_01.',
    },
  ];

  for (let i = 0; i < additionalReports.length; i++) {
    await page.getByRole('textbox').fill(additionalReports[i].text);
    await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).click();
    await page.getByText(`Lịch sử báo cáo trong phiên (${i + 2})`).waitFor({ timeout: 90_000 });
    await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).waitFor({ timeout: 90_000 });
    await page.waitForTimeout(500);
  }

  // Audit all 6 analyzed reports in chronological order (oldest first)
  const cohortAudit = await page.evaluate(async () => {
    const list = await (await fetch('/api/v1/reports')).json();
    const items = [...(list.items ?? [])].reverse();
    const out = [];
    for (const item of items) {
      const detail = await (await fetch(`/api/v1/reports/${item.reportId}`)).json();
      const src = detail.sourceTextRedacted ?? '';
      const quotes = detail.assessment?.matchedIndicators ?? [];
      out.push({
        reportId: item.reportId,
        status: detail.status,
        riskLevel: detail.assessment?.riskLevel,
        suspectedType: detail.extraction?.suspectedType ?? detail.suspectedType,
        indicatorCount: quotes.length,
        allGrounded: quotes.every((q) => typeof q.quote === 'string' && src.includes(q.quote)),
        knowledgeStatus: detail.assessment?.knowledgeStatus,
      });
    }
    return out;
  });
  assert(cohortAudit.length === 6, `Expected 6 reports, got ${cohortAudit.length}`);
  const labeledCohort = cohortAudit.map((row, idx) => ({
    label: idx === 0 ? 'task_scam_1' : additionalReports[idx - 1].label,
    ...row,
  }));
  reportOut.sixReportCohort = labeledCohort;

  const taskScamIds = new Set(labeledCohort.slice(0, 3).map((x) => x.reportId));
  const controlIds = new Set(labeledCohort.slice(3).map((x) => x.reportId));

  // 3. Run M3 Discovery Scan (0 AI calls) & inspect candidate cluster purity
  await page.getByRole('link', { name: 'Khám phá thủ đoạn mới' }).click();
  await page.waitForURL(/\/discovery$/, { timeout: 15_000 });
  const scanT0 = Date.now();
  await page.getByRole('button', { name: 'Quét báo cáo' }).click();
  await page.getByText(/Đã quét:/).waitFor({ timeout: 25_000 });
  const scanElapsedMs = Date.now() - scanT0;
  await page.waitForTimeout(400);
  await page.screenshot({ path: path.join(SHOT_DIR, '02-m6-discovery-scan.png'), fullPage: true });
  reportOut.screenshots.push('docs/screenshots/v5-m6-stage1/02-m6-discovery-scan.png');

  const discoverySnap = await page.evaluate(async () => {
    const list = await (await fetch('/api/v1/discovery/candidates')).json();
    const first = list.items?.[0];
    const cid = first?.id ?? first?.candidateId ?? null;
    let firstDetail = null;
    if (cid) {
      firstDetail = await (await fetch(`/api/v1/discovery/candidates/${cid}`)).json();
    }
    return {
      totalCandidates: list.totalCount ?? list.items?.length ?? 0,
      firstCandidate: first
        ? {
            candidateId: cid,
            status: first.status,
            memberCount: first.memberCount,
            cohesion: first.cohesion,
            meanSimilarity: first.meanSimilarity,
            coverageStatus: first.coverageStatus,
            memberReportIds: (firstDetail?.members ?? []).map((m) => m.reportId),
          }
        : null,
    };
  });

  let controlMergedIntoCluster = false;
  if (discoverySnap.firstCandidate?.memberReportIds?.length) {
    controlMergedIntoCluster = discoverySnap.firstCandidate.memberReportIds.some((id) => controlIds.has(id));
    assert(!controlMergedIntoCluster, 'Control report (benign/insufficient/delivery) was wrongly merged into task-scam Discovery candidate');
  }
  reportOut.discovery = {
    scanElapsedMs,
    ...discoverySnap,
    controlMergedIntoCluster,
  };

  // 4. Create Pattern Card draft PAT-001 (from Discovery candidate if surfaced, else from task_scam_1..3 in Investigation)
  const canReviewCount = await page.getByRole('button', { name: 'Rà soát và tạo bản nháp' }).count();
  if (canReviewCount > 0) {
    await page.getByPlaceholder(/Cụm 3 báo cáo cùng mô thức/).fill('Xác nhận cụm lừa đảo cộng tác viên nhiệm vụ từ Hybrid M6.');
    await page.getByLabel(/Tôi đã đối chiếu bằng chứng trích dẫn nguồn/).check();
    await page.getByRole('button', { name: 'Rà soát và tạo bản nháp' }).click();
    reportOut.patternLifecycle.draftOrigin = 'discovery_candidate';
  } else {
    // Fallback honestly to /investigation selecting only task-scam reports
    await page.evaluate(async (ids) => {
      const s = await (await fetch('/api/v1/session')).json();
      const resp = await fetch('/api/v1/patterns/drafts', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'X-CSRF-Token': s.csrfToken },
        body: JSON.stringify({ reportIds: ids }),
      });
      if (!resp.ok) throw new Error(`Draft fallback failed: ${resp.status}`);
      const d = await resp.json();
      window.location.href = `/patterns?selected=${d.patternId}`;
    }, [...taskScamIds]);
    reportOut.patternLifecycle.draftOrigin = 'investigation_fallback';
  }
  await page.waitForURL(/\/patterns\?selected=/, { timeout: 90_000 });
  await page.waitForTimeout(400);

  // 5. Verify /workspace before approve (activeCards === 0, draftVersions >= 1, 0 AI calls)
  await page.getByRole('link', { name: 'Tổng quan' }).click();
  await page.waitForURL(/\/workspace$/, { timeout: 15_000 });
  await page.getByText(/Những việc cần chú ý/).waitFor({ timeout: 15_000 });
  await page.waitForTimeout(400);
  await page.screenshot({ path: path.join(SHOT_DIR, '03-m6-workspace-draft.png'), fullPage: true });
  reportOut.screenshots.push('docs/screenshots/v5-m6-stage1/03-m6-workspace-draft.png');

  const draftOverview = await page.evaluate(async () => (await fetch('/api/v1/dashboard/overview?days=7')).json());
  assert(draftOverview.period.totalReports === 6, `Expected 6 reports in workspace, got ${draftOverview.period.totalReports}`);
  assert(draftOverview.knowledge.activeCards === 0, 'Draft Pattern Card must NOT count as activeCards');
  assert(draftOverview.knowledge.draftVersions >= 1, 'Expected draftVersions >= 1');
  reportOut.workspaceBeforeApprove = {
    period: draftOverview.period,
    knowledge: draftOverview.knowledge,
    queues: draftOverview.queues,
  };

  // 6. Approve PAT-001 v1 on /patterns
  await page.getByRole('link', { name: 'Kho tri thức' }).click();
  await page.waitForURL(/\/patterns$/, { timeout: 15_000 });
  await page.getByRole('checkbox', { name: /Tôi xác nhận đã đối chiếu/ }).check();
  await page.getByPlaceholder(/Nhập lý do phê duyệt/).fill('Phê duyệt tri thức cộng tác viên nhiệm vụ cho kiểm chứng Hybrid M6.');
  await page.getByRole('button', { name: /Phê duyệt & Phát hành/ }).click();
  await page.getByText(/Đã phê duyệt & tạo vector truy xuất RAG/).waitFor({ timeout: 45_000 });
  await page.evaluate(() => window.scrollTo(0, 0));
  await page.waitForTimeout(300);
  await page.screenshot({ path: path.join(SHOT_DIR, '04-m6-pattern-approved.png'), fullPage: true });
  reportOut.screenshots.push('docs/screenshots/v5-m6-stage1/04-m6-pattern-approved.png');
  reportOut.patternLifecycle.approved = true;

  // 7. Switch to Reporter & test Unseen Variant #1 (pre-revoke) on /protect -> expect RAG match
  await page.evaluate(async () => {
    const s = await (await fetch('/api/v1/session')).json();
    const r = await fetch('/api/v1/demo/role', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-CSRF-Token': s.csrfToken },
      body: JSON.stringify({ role: 'reporter' }),
    });
    if (!r.ok) throw new Error(`Switch to reporter failed: ${r.status}`);
  });
  await page.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
  await page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 15_000 });
  await page.getByRole('textbox').fill(
    '[DỮ LIỆU GIẢ LẬP] Kênh việc làm trực tuyến tuyển cộng tác viên tăng tương tác gian hàng hưởng hoa hồng 25%, khi rút gốc và thưởng hệ thống khóa lệnh bắt nộp phí giải ngân vào DEMO_TASK_M6_88.'
  );
  const consent2 = page.getByRole('checkbox');
  if (!(await consent2.isChecked())) await consent2.check();
  await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();
  await page.locator('h1, h2').filter({ hasText: /Khoan chuyển tiền!|Cần kiểm tra thêm|Chưa thấy dấu hiệu/ }).first().waitFor({ timeout: 90_000 });
  await page.waitForTimeout(400);
  await page.screenshot({ path: path.join(SHOT_DIR, '05-m6-protect-rag-matched.png'), fullPage: true });
  reportOut.screenshots.push('docs/screenshots/v5-m6-stage1/05-m6-protect-rag-matched.png');

  const variant1Audit = await page.evaluate(async () => {
    const list = await (await fetch('/api/v1/reports')).json();
    const id = list.items?.[0]?.reportId;
    const d = await (await fetch(`/api/v1/reports/${id}`)).json();
    return {
      reportId: id,
      riskLevel: d.assessment?.riskLevel,
      knowledgeStatus: d.assessment?.knowledgeStatus,
      citations: (d.assessment?.patternCitations ?? []).map((c) => ({
        patternCode: c.patternCode,
        versionNo: c.versionNo,
        cardCurrentStatus: c.cardCurrentStatus,
      })),
    };
  });
  assert(variant1Audit.knowledgeStatus === 'matched', `Expected pre-revoke variant knowledgeStatus='matched', got ${variant1Audit.knowledgeStatus}`);
  assert(variant1Audit.citations.some((c) => c.cardCurrentStatus === 'active'), 'Expected active citation before revoke');
  reportOut.preRevokeVariant = variant1Audit;

  // 8. Switch back to Analyst & revoke PAT-001 -> verify activeCards === 0
  await page.evaluate(async () => {
    const s = await (await fetch('/api/v1/session')).json();
    const r = await fetch('/api/v1/demo/role', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-CSRF-Token': s.csrfToken },
      body: JSON.stringify({ role: 'analyst' }),
    });
    if (!r.ok) throw new Error(`Switch to analyst failed: ${r.status}`);
  });
  await page.goto(`${BASE_URL}/patterns`, { waitUntil: 'networkidle' });
  await page.getByRole('button', { name: 'Thu hồi thẻ' }).click();
  await page.getByLabel(/Lý do thu hồi/).fill('Kiểm chứng loại bỏ RAG sau thu hồi tri thức Hybrid M6.');
  await page.getByRole('button', { name: 'Xác nhận thu hồi' }).click();
  await page.getByText(/Đã thu hồi Pattern Card/).waitFor({ timeout: 25_000 });
  reportOut.patternLifecycle.revoked = true;

  const afterRevokeOverview = await page.evaluate(async () => (await fetch('/api/v1/dashboard/overview?days=7')).json());
  assert(afterRevokeOverview.knowledge.activeCards === 0, 'Expected activeCards === 0 after revoke');
  reportOut.patternLifecycle.activeCardsAfterRevoke = afterRevokeOverview.knowledge.activeCards;

  // 9. Switch to Reporter: check historical variant1 preserves 'revoked' citation, then analyze Unseen Variant #2 (post-revoke) -> must NOT cite revoked card!
  await page.evaluate(async () => {
    const s = await (await fetch('/api/v1/session')).json();
    const r = await fetch('/api/v1/demo/role', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-CSRF-Token': s.csrfToken },
      body: JSON.stringify({ role: 'reporter' }),
    });
    if (!r.ok) throw new Error(`Switch to reporter failed: ${r.status}`);
  });

  const historicalAudit = await page.evaluate(async (v1Id) => {
    const d = await (await fetch(`/api/v1/reports/${v1Id}`)).json();
    return {
      reportId: v1Id,
      knowledgeStatus: d.assessment?.knowledgeStatus,
      citations: (d.assessment?.patternCitations ?? []).map((c) => ({
        patternCode: c.patternCode,
        versionNo: c.versionNo,
        cardCurrentStatus: c.cardCurrentStatus,
      })),
      leakedKeys: ['extraction', 'entities', 'similarMatches', 'evidenceLinks'].filter((k) => k in d),
    };
  }, variant1Audit.reportId);
  assert(historicalAudit.leakedKeys.length === 0, 'Historical reporter check leaked analyst keys');
  assert(historicalAudit.citations.some((c) => c.cardCurrentStatus === 'revoked'), 'Historical citation did not preserve revoked status');
  reportOut.historicalAfterRevoke = historicalAudit;

  await page.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
  await page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 15_000 });
  await page.getByRole('textbox').fill(
    '[DỮ LIỆU GIẢ LẬP] Nhóm tuyển cộng tác viên duyệt đơn hàng điện máy hoa hồng 18%, thông báo sai cú pháp rút tiền và yêu cầu đóng phí đối ứng vào DEMO_TASK_M6_99 để mở băng tài khoản.'
  );
  const consent3 = page.getByRole('checkbox');
  if (!(await consent3.isChecked())) await consent3.check();
  await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();
  await page.locator('h1, h2').filter({ hasText: /Khoan chuyển tiền!|Cần kiểm tra thêm|Chưa thấy dấu hiệu/ }).first().waitFor({ timeout: 90_000 });
  await page.waitForTimeout(400);
  await page.screenshot({ path: path.join(SHOT_DIR, '06-m6-protect-post-revoke-excluded.png'), fullPage: true });
  reportOut.screenshots.push('docs/screenshots/v5-m6-stage1/06-m6-protect-post-revoke-excluded.png');

  const variant2Audit = await page.evaluate(async () => {
    const list = await (await fetch('/api/v1/reports')).json();
    const id = list.items?.[0]?.reportId;
    const d = await (await fetch(`/api/v1/reports/${id}`)).json();
    const src = d.sourceTextRedacted ?? '';
    const quotes = d.assessment?.matchedIndicators ?? [];
    return {
      reportId: id,
      riskLevel: d.assessment?.riskLevel,
      knowledgeStatus: d.assessment?.knowledgeStatus,
      citationsCount: (d.assessment?.patternCitations ?? []).length,
      allGrounded: quotes.every((q) => typeof q.quote === 'string' && src.includes(q.quote)),
      leakedKeys: ['extraction', 'entities', 'similarMatches', 'evidenceLinks'].filter((k) => k in d),
    };
  });
  assert(variant2Audit.leakedKeys.length === 0, 'Post-revoke variant leaked analyst keys');
  assert(variant2Audit.knowledgeStatus !== 'matched' && variant2Audit.citationsCount === 0, `Revoked card was still retrieved/cited! knowledgeStatus=${variant2Audit.knowledgeStatus}, citations=${variant2Audit.citationsCount}`);
  assert(variant2Audit.allGrounded, 'Post-revoke variant had ungrounded quote');
  reportOut.postRevokeVariant = variant2Audit;
} catch (err) {
  reportOut.errors.push(String(err));
  throw err;
} finally {
  fs.writeFileSync(OUT_JSON, JSON.stringify(reportOut, null, 2), 'utf8');
  await browser.close();
}

console.log(JSON.stringify({
  status: 'PASS_LOCAL_DOCKER_HYBRID_E2E',
  workspaceDisplayId: reportOut.workspaceDisplayId,
  cohortCount: reportOut.sixReportCohort.length,
  discoveryCandidates: reportOut.discovery.totalCandidates,
  draftOrigin: reportOut.patternLifecycle.draftOrigin,
  preRevokeKnowledge: reportOut.preRevokeVariant.knowledgeStatus,
  historicalRevokedCitation: reportOut.historicalAfterRevoke.citations?.[0]?.cardCurrentStatus,
  postRevokeKnowledge: reportOut.postRevokeVariant.knowledgeStatus,
  postRevokeCitationsCount: reportOut.postRevokeVariant.citationsCount,
  outJson: OUT_JSON,
}, null, 2));
