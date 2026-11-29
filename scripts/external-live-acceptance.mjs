import fs from 'node:fs';
import path from 'node:path';
import { chromium } from '../src/scamgraph-web/node_modules/@playwright/test/index.mjs';

/**
 * External Live Public HTTPS Acceptance Runner (M1.5G — Gate G1).
 *
 * Usage:
 *   STAGING_URL=https://scamgraph-v5.onrender.com OUT_JSON=docs/evidence/v5-staging-live-acceptance.sanitized.json node scripts/external-live-acceptance.mjs
 *
 * Respects staging Free Tier caps:
 *   - Uses 2 Playwright browser contexts (WS_3 and WS_4) + 1 final workspace rate-limit probe (WS_5 + 6th -> 429)
 *   - Uses <= 6 billable AI calls in WS_3 and 1 billable AI call in WS_4 (paced 5000ms apart, well inside 15 RPM / 500 RPD)
 *   - Saves screenshots to docs/screenshots/v5-staging/
 *   - Writes strictly sanitized JSON report (0 cookies, 0 CSRF tokens, 0 session IDs)
 */
const BASE_URL = (process.env.STAGING_URL || process.env.E2E_BASE_URL || '').replace(/\/+$/, '');
const ALLOW_HTTP_LOCAL = process.env.ALLOW_HTTP_LOCAL === 'true';
const SHOT_DIR = path.resolve(process.cwd(), 'docs/screenshots/v5-staging');
const OUT_JSON = process.env.OUT_JSON || '';
const AI_PACING_MS = 5000;

if (!BASE_URL) {
  console.error('ERROR: Set STAGING_URL=https://<public-domain> (or E2E_BASE_URL=...).');
  process.exit(1);
}
if (!BASE_URL.startsWith('https://') && !ALLOW_HTTP_LOCAL) {
  console.error('ERROR: STAGING_URL must be https:// (set ALLOW_HTTP_LOCAL=true only for local rehearsal).');
  process.exit(1);
}

fs.mkdirSync(SHOT_DIR, { recursive: true });

function assert(cond, msg) {
  if (!cond) throw new Error(msg);
}

async function run() {
  const report = {
    baseUrl: BASE_URL,
    executedAtUtc: new Date().toISOString(),
    coldStartOrWarmReadyMs: null,
    protect: {},
    discoveryAndLifecycle: {},
    workspace: {},
    isolationAndGuards: {},
    screenshots: [],
    errors: [],
  };

  // Measure initial health & ready probe
  const t0 = Date.now();
  const readyResp = await fetch(`${BASE_URL}/api/v1/health/ready`);
  report.coldStartOrWarmReadyMs = Date.now() - t0;
  const readyText = await readyResp.text();
  assert(readyResp.status === 200, `/api/v1/health/ready failed (${readyResp.status}): ${readyText}`);

  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const ctxA = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  const page = await ctxA.newPage();

  try {
    // =========================================================================
    // CONTEXT A (WS_3): 6 AI ops total -> Op1 Protect, Op2-3 Report, Op4 Draft,
    //                   Op5 Approve, Op6 Unseen Variant (+ 0-AI Scan & Revoke)
    // =========================================================================
    await page.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
    await page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 30_000 });
    const sessionSnapA = await page.evaluate(async () => {
      const d = await (await fetch('/api/v1/session')).json();
      return { workspaceDisplayId: d.workspaceDisplayId, role: d.role, aiMode: d.aiMode, features: d.features };
    });
    assert(sessionSnapA.aiMode === 'live', `Expected aiMode=live, got ${sessionSnapA.aiMode}`);
    report.protect.wsADisplayId = sessionSnapA.workspaceDisplayId;

    // AI Op 1: Task-scam #1 through Protect Consumer UX
    await page.getByRole('textbox').fill(
      '[DỮ LIỆU GIẢ LẬP] Thông báo tuyển cộng tác viên làm nhiệm vụ thích video chốt đơn ảo thưởng hoa hồng 15%, yêu cầu chuyển phí kích hoạt vào DEMO_TASK_STAGE_01 qua task-stage.invalid mới cho rút tiền.'
    );
    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();

    await page
      .locator('h1, h2')
      .filter({ hasText: /Khoan chuyển tiền!|Cần kiểm tra thêm|Chưa thấy dấu hiệu/ })
      .first()
      .waitFor({ timeout: 60_000 });
    await page.waitForTimeout(400);
    await page.screenshot({ path: path.join(SHOT_DIR, '01-staging-protect-result-desktop.png'), fullPage: true });
    report.screenshots.push('docs/screenshots/v5-staging/01-staging-protect-result-desktop.png');
    report.protect.scamHeading = await page.locator('h1, h2').first().innerText();

    // Verify Reporter DTO privacy & grounded quotes via API
    const firstReportAudit = await page.evaluate(async () => {
      const list = await (await fetch('/api/v1/reports')).json();
      const firstId = list.items?.[0]?.reportId;
      const detail = await (await fetch(`/api/v1/reports/${firstId}`)).json();
      const leakedKeys = ['extraction', 'entities', 'similarMatches', 'evidenceLinks', 'normalizedKeyHmac'].filter(
        (k) => k in detail
      );
      const sourceText = detail.sourceTextRedacted ?? '';
      const quotes = detail.assessment?.matchedIndicators ?? [];
      const allGrounded = quotes.every((q) => typeof q.quote === 'string' && sourceText.includes(q.quote));
      return {
        status: detail.status,
        riskLevel: detail.assessment?.riskLevel,
        indicatorCount: quotes.length,
        allGrounded,
        leakedKeys,
      };
    });
    assert(firstReportAudit.status === 'analyzed', `Expected analyzed, got ${firstReportAudit.status}`);
    assert(firstReportAudit.leakedKeys.length === 0, `Leaked analyst keys: ${firstReportAudit.leakedKeys.join(',')}`);
    assert(firstReportAudit.allGrounded, 'Unverified/ungrounded quote returned on live Protect assessment');
    report.protect.firstReportAudit = firstReportAudit;

    // History drawer check
    await page.getByRole('button', { name: /Lịch sử/i }).click();
    await page.getByRole('heading', { name: 'Lịch sử kiểm tra' }).waitFor({ timeout: 10_000 });
    await page.waitForTimeout(300);
    await page.screenshot({ path: path.join(SHOT_DIR, '02-staging-protect-history.png') });
    report.screenshots.push('docs/screenshots/v5-staging/02-staging-protect-history.png');
    await page.keyboard.press('Escape');

    await page.waitForTimeout(AI_PACING_MS);

    // Switch to Analyst workspace via Demo menu
    await page.getByRole('button', { name: /Mở menu chế độ Demo/i }).click();
    await page.getByRole('button', { name: 'Không gian chuyên viên (Demo)' }).click();
    await page.waitForURL(/\/investigation$/, { timeout: 20_000 });

    // Submit Task-Scam #2 & #3 via /report (AI Op 2 & AI Op 3)
    await page.getByRole('link', { name: 'Tiếp nhận báo cáo' }).click();
    await page.waitForURL(/\/report$/, { timeout: 15_000 });

    const moreTaskScamReports = [
      '[DỮ LIỆU GIẢ LẬP] Nhóm Telegram rủ làm nhiệm vụ đánh giá sản phẩm nhận hoa hồng 20%, khi rút tiền hệ thống báo lỗi ép chuyển phí xác minh tài khoản vào DEMO_TASK_STAGE_01 mới mở khóa rút tiền.',
      '[DỮ LIỆU GIẢ LẬP] Tin nhắn mời làm cộng tác viên thương mại điện tử chốt đơn theo cấp và yêu cầu nộp phí bảo đảm vào DEMO_TASK_STAGE_02 qua task-stage.invalid.',
    ];

    for (let i = 0; i < moreTaskScamReports.length; i++) {
      await page.getByRole('textbox').fill(moreTaskScamReports[i]);
      await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).click();
      await page.getByText(`Lịch sử báo cáo trong phiên (${i + 2})`).waitFor({ timeout: 60_000 });
      await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).waitFor({ timeout: 60_000 });
      await page.waitForTimeout(AI_PACING_MS);
    }

    // Run M3 Discovery Scan (0 AI calls!)
    await page.getByRole('link', { name: 'Khám phá thủ đoạn mới' }).click();
    await page.waitForURL(/\/discovery$/, { timeout: 15_000 });
    await page.getByRole('button', { name: 'Quét báo cáo' }).click();
    await page.getByText(/Đã quét:/).waitFor({ timeout: 25_000 });
    await page.waitForTimeout(500);
    await page.screenshot({ path: path.join(SHOT_DIR, '03-staging-discovery-desktop.png'), fullPage: true });
    report.screenshots.push('docs/screenshots/v5-staging/03-staging-discovery-desktop.png');

    const discoverySnap = await page.evaluate(async () => {
      const list = await (await fetch('/api/v1/discovery/candidates')).json();
      const first = list.items?.[0];
      return {
        totalCandidates: list.totalCount ?? list.items?.length ?? 0,
        firstCandidate: first
          ? {
              status: first.status,
              memberCount: first.memberCount,
              cohesion: first.cohesion,
              meanSimilarity: first.meanSimilarity,
              coverageStatus: first.coverageStatus,
            }
          : null,
      };
    });
    report.discoveryAndLifecycle.discoveryScan = discoverySnap;

    // AI Op 4: Create Pattern Card draft (prefer Discovery candidate review if surfaced, else /investigation)
    const canReviewBtnCount = await page.getByRole('button', { name: /Đi tới rà soát/ }).count();
    if (canReviewBtnCount > 0) {
      await page.getByRole('button', { name: /Đi tới rà soát/ }).click();
      await page.getByPlaceholder(/Ghi chú lý do rà soát/).fill('Kiểm chứng cụm lừa đảo nhiệm vụ trên Render staging M1.5G.');
      await page.locator('#discovery-review-actions input[type="checkbox"]').check();
      await page.getByRole('button', { name: /Rà soát và tạo bản nháp/ }).click();
      report.discoveryAndLifecycle.draftOrigin = 'discovery_candidate';
    } else {
      await page.getByRole('link', { name: 'Không gian điều tra' }).click();
      await page.waitForURL(/\/investigation$/, { timeout: 15_000 });
      await page.locator('input[type="checkbox"]:not(:disabled)').first().check();
      await page.getByRole('button', { name: /Tạo Pattern Card nháp/ }).click();
      report.discoveryAndLifecycle.draftOrigin = 'investigation_fallback';
    }
    await page.waitForURL(/\/patterns\?selected=/, { timeout: 60_000 });
    await page.waitForTimeout(400);

    // Verify Workspace overview while Pattern Card is draft_only (activeCards === 0, 0 AI calls!)
    await page.getByRole('link', { name: 'Tổng quan' }).click();
    await page.waitForURL(/\/workspace$/, { timeout: 15_000 });
    await page.getByText(/Những việc cần chú ý/).waitFor({ timeout: 15_000 });
    await page.waitForTimeout(400);
    await page.screenshot({ path: path.join(SHOT_DIR, '04-staging-workspace-desktop.png'), fullPage: true });
    report.screenshots.push('docs/screenshots/v5-staging/04-staging-workspace-desktop.png');

    const draftOverview = await page.evaluate(async () => (await fetch('/api/v1/dashboard/overview?days=7')).json());
    assert(draftOverview.period.totalReports === 3, `Expected 3 reports in WS_3, got ${draftOverview.period.totalReports}`);
    assert(draftOverview.knowledge.activeCards === 0, 'Draft Pattern Card must NOT appear as activeCards');
    assert(draftOverview.knowledge.draftVersions >= 1, 'Expected at least 1 draftVersion');
    report.workspace.beforeApprove = {
      period: draftOverview.period,
      knowledge: draftOverview.knowledge,
      queues: draftOverview.queues,
    };

    await page.waitForTimeout(AI_PACING_MS);

    // AI Op 5: Approve Pattern Card v1
    await page.getByRole('link', { name: 'Kho tri thức' }).click();
    await page.waitForURL(/\/patterns$/, { timeout: 15_000 });
    await page.getByRole('checkbox', { name: /Tôi xác nhận đã đối chiếu/ }).check();
    await page.getByPlaceholder(/Nhập lý do phê duyệt/).fill('Xác nhận tri thức kiểm chứng qua M1.5G public HTTPS acceptance.');
    await page.getByRole('button', { name: /Phê duyệt & Phát hành/ }).click();
    await page.getByText(/Đã phê duyệt & tạo vector truy xuất RAG/).waitFor({ timeout: 45_000 });
    await page.evaluate(() => window.scrollTo(0, 0));
    await page.waitForTimeout(300);
    await page.screenshot({ path: path.join(SHOT_DIR, '05-staging-patterns-approved-desktop.png'), fullPage: true });
    report.screenshots.push('docs/screenshots/v5-staging/05-staging-patterns-approved-desktop.png');
    report.discoveryAndLifecycle.approved = true;

    await page.waitForTimeout(AI_PACING_MS);

    // AI Op 6: Analyze unseen variant on /protect against newly approved active card
    await page.getByRole('link', { name: 'Kiểm tra trước giao dịch' }).click();
    await page.waitForURL(/\/protect$/, { timeout: 15_000 });
    await page.getByRole('textbox').fill(
      '[DỮ LIỆU GIẢ LẬP] Kênh Telegram mời làm nhiệm vụ cộng tác viên chốt đơn hoàn hoa hồng 22%, bắt chuyển phí giải ngân vào DEMO_TASK_STAGE_99 để mở khóa rút tiền.'
    );
    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();
    await page
      .locator('h1, h2')
      .filter({ hasText: /Khoan chuyển tiền!|Cần kiểm tra thêm|Chưa thấy dấu hiệu/ })
      .first()
      .waitFor({ timeout: 60_000 });
    await page.waitForTimeout(400);
    await page.screenshot({ path: path.join(SHOT_DIR, '06-staging-protect-rag-match-desktop.png'), fullPage: true });
    report.screenshots.push('docs/screenshots/v5-staging/06-staging-protect-rag-match-desktop.png');

    const variantCheck = await page.evaluate(async () => {
      const list = await (await fetch('/api/v1/reports')).json();
      const variantId = list.items?.[0]?.reportId;
      const detail = await (await fetch(`/api/v1/reports/${variantId}`)).json();
      return {
        variantReportId: variantId,
        riskLevel: detail.assessment?.riskLevel ?? detail.riskLevel,
        retrievalStatus: detail.retrievalStatus ?? detail.assessment?.knowledgeStatus,
      };
    });
    report.discoveryAndLifecycle.variantHeading = await page.locator('h1, h2').first().innerText();
    report.discoveryAndLifecycle.variantCheckBeforeRevoke = variantCheck;
    report.discoveryAndLifecycle.variantMatchVisible = (await page.getByText('Thủ đoạn tương tự').count()) > 0;

    // Revoke Pattern Card (0 AI calls!) -> activeCards returns to 0
    await page.goto(`${BASE_URL}/patterns`, { waitUntil: 'networkidle' });
    await page.getByRole('button', { name: 'Thu hồi thẻ' }).click();
    await page.getByLabel(/Lý do thu hồi/).fill('Kiểm chứng thu hồi tri thức & bảo toàn trích dẫn cũ M1.5G.');
    await page.getByRole('button', { name: 'Xác nhận thu hồi' }).click();
    await page.getByText(/Đã thu hồi Pattern Card/).waitFor({ timeout: 25_000 });

    const postRevokeOverview = await page.evaluate(async () => (await fetch('/api/v1/dashboard/overview?days=7')).json());
    assert(postRevokeOverview.knowledge.activeCards === 0, 'Revoked card must return activeCards to 0');
    report.workspace.afterRevoke = {
      period: postRevokeOverview.period,
      knowledge: postRevokeOverview.knowledge,
      queues: postRevokeOverview.queues,
    };

    // Mobile 390x844 Analyst Drawer screenshot on live public domain
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`${BASE_URL}/workspace`, { waitUntil: 'networkidle' });
    await page.getByRole('button', { name: 'Mở menu điều hướng' }).click();
    await page.getByRole('link', { name: 'Kho tri thức' }).waitFor({ timeout: 10_000 });
    await page.waitForTimeout(350);
    await page.screenshot({ path: path.join(SHOT_DIR, '07-staging-mobile-analyst-drawer.png') });
    report.screenshots.push('docs/screenshots/v5-staging/07-staging-mobile-analyst-drawer.png');

    // Switch back to Reporter & verify historical variant preserves revoked provenance without leaks
    const historicalReporterSnap = await page.evaluate(async (reportId) => {
      const s0 = await (await fetch('/api/v1/session')).json();
      await fetch('/api/v1/demo/role', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'X-CSRF-Token': s0.csrfToken },
        body: JSON.stringify({ role: 'reporter' }),
      });
      const repDetail = await (await fetch(`/api/v1/reports/${reportId}`)).json();
      return {
        knowledgeStatus: repDetail.assessment?.knowledgeStatus,
        citations: (repDetail.assessment?.patternCitations ?? []).map((c) => ({
          patternCode: c.patternCode,
          versionNo: c.versionNo,
          cardCurrentStatus: c.cardCurrentStatus,
        })),
        leakedKeys: ['extraction', 'entities', 'similarMatches', 'evidenceLinks'].filter((k) => k in repDetail),
      };
    }, variantCheck.variantReportId);
    assert(historicalReporterSnap.leakedKeys.length === 0, 'Reporter historical lookup leaked analyst keys');
    report.discoveryAndLifecycle.historicalAfterRevoke = historicalReporterSnap;

    await page.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
    await page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 15_000 });
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    assert(overflow <= 2, `Mobile /protect overflow ${overflow}px`);
    await page.screenshot({ path: path.join(SHOT_DIR, '08-staging-mobile-protect.png') });
    report.screenshots.push('docs/screenshots/v5-staging/08-staging-mobile-protect.png');

    // =========================================================================
    // CONTEXT B (WS_4): Isolation + Prohibited Secret 422 + Benign AI Op
    // =========================================================================
    const ctxB = await browser.newContext({ viewport: { width: 1440, height: 900 } });
    const pageB = await ctxB.newPage();
    await pageB.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
    await pageB.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 20_000 });

    const isoCheck = await pageB.evaluate(async (foreignReportId) => {
      const s = await (await fetch('/api/v1/session')).json();
      const list = await (await fetch('/api/v1/reports')).json();
      const crossResp = await fetch(`/api/v1/reports/${foreignReportId}`);
      const secretResp = await fetch('/api/v1/reports', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'X-CSRF-Token': s.csrfToken, 'Idempotency-Key': crypto.randomUUID() },
        body: JSON.stringify({ text: 'Đoạn thử chứa key bị cấm sk-proj-TestSecretKey9876543210abcdef không được lưu.' }),
      });
      return {
        wsBDisplayId: s.workspaceDisplayId,
        listCount: list.items?.length ?? -1,
        crossStatus: crossResp.status,
        prohibitedSecretStatus: secretResp.status,
      };
    }, variantCheck.variantReportId);

    assert(isoCheck.wsBDisplayId !== sessionSnapA.workspaceDisplayId, 'WS_4 shared workspace with WS_3');
    assert(isoCheck.listCount === 0, `Fresh WS_4 saw ${isoCheck.listCount} leaked reports`);
    assert(isoCheck.crossStatus === 404, `Expected 404 for cross-workspace report, got ${isoCheck.crossStatus}`);
    assert(isoCheck.prohibitedSecretStatus === 422, `Expected 422 for prohibited secret input, got ${isoCheck.prohibitedSecretStatus}`);
    report.isolationAndGuards = isoCheck;

    // Benign bank maintenance scenario with Gemini live
    await pageB.waitForTimeout(AI_PACING_MS);
    await pageB.getByRole('textbox').fill(
      '[DỮ LIỆU GIẢ LẬP] Thông báo bảo trì hệ thống định kỳ từ ngân hàng chính thống: Chúng tôi không thu bất kỳ khoản phí nào, không yêu cầu cung cấp OTP; vui lòng tra cứu trực tiếp trên ứng dụng chính thức.'
    );
    await pageB.getByRole('checkbox').check();
    await pageB.getByRole('button', { name: 'Kiểm tra với AI' }).click();
    await pageB
      .locator('h1, h2')
      .filter({ hasText: /Chưa thấy dấu hiệu rõ ràng|Cần kiểm tra thêm|Khoan chuyển tiền!/ })
      .first()
      .waitFor({ timeout: 60_000 });
    await pageB.waitForTimeout(400);
    await pageB.screenshot({ path: path.join(SHOT_DIR, '09-staging-protect-benign-desktop.png'), fullPage: true });
    report.screenshots.push('docs/screenshots/v5-staging/09-staging-protect-benign-desktop.png');
    report.protect.benignHeading = await pageB.locator('h1, h2').first().innerText();
    await ctxB.close();

    // =========================================================================
    // RENDER PROXY IP RATE LIMIT CHECK (exhaust remaining <=5/hr slots -> 429)
    // =========================================================================
    let rateLimited = false;
    let extraCreatesBefore429 = 0;
    for (let attempt = 0; attempt < 6; attempt++) {
      const probeResp = await fetch(`${BASE_URL}/api/v1/demo/workspaces`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: '{}',
      });
      if (probeResp.status === 429) {
        const errBody = await probeResp.json();
        assert(errBody.code === 'WORKSPACE_CREATE_RATE_LIMIT', `Expected WORKSPACE_CREATE_RATE_LIMIT, got ${errBody.code}`);
        report.isolationAndGuards.ipRateLimitStatus = probeResp.status;
        report.isolationAndGuards.ipRateLimitCode = errBody.code;
        report.isolationAndGuards.extraCreatesBefore429 = extraCreatesBefore429;
        rateLimited = true;
        break;
      }
      assert(probeResp.status === 201 || probeResp.status === 200, `Unexpected workspace create probe status: ${probeResp.status}`);
      extraCreatesBefore429++;
    }
    assert(rateLimited, 'Expected public Render proxy client-IP workspace rate limit (429) within <=5 creates/hr');

    console.log('PASS_LIVE_EXTERNAL_ACCEPTANCE');
  } catch (err) {
    report.errors.push(String(err));
    throw err;
  } finally {
    if (OUT_JSON) {
      fs.writeFileSync(OUT_JSON, JSON.stringify(report, null, 2), 'utf8');
    }
    await browser.close();
  }
}

run().catch((err) => {
  console.error('EXTERNAL_ACCEPTANCE_FAILED:', err);
  process.exit(1);
});
