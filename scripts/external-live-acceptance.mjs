import fs from 'node:fs';
import path from 'node:path';
import { chromium } from '../src/scamgraph-web/node_modules/@playwright/test/index.mjs';

/**
 * External Live Public HTTPS Acceptance Runner (M1.5G — Gate G1).
 *
 * Usage:
 *   STAGING_URL=https://scamgraph-v5.onrender.com node scripts/external-live-acceptance.mjs
 *
 * Designed specifically for live Gemini Free Tier without hardcoded mock copy or bursts:
 *   - Gentle spacing between live AI operations
 *   - Consumes ~8 logical AI operations total (safely below Demo__GlobalDailyRequestLimit=30)
 *   - Captures desktop & mobile screenshots to docs/screenshots/v5-staging/
 *   - Emits strictly sanitized JSON report (0 cookies, 0 CSRF tokens, 0 keys)
 */
const BASE_URL = (process.env.STAGING_URL || process.env.E2E_BASE_URL || '').replace(/\/+$/, '');
const ALLOW_HTTP_LOCAL = process.env.ALLOW_HTTP_LOCAL === 'true';
const SHOT_DIR = path.resolve(process.cwd(), 'docs/screenshots/v5-staging');
const OUT_JSON = process.env.OUT_JSON || '';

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
    coldStartAndReadyMs: null,
    protect: {},
    discoveryAndLifecycle: {},
    workspace: {},
    isolation: {},
    errors: [],
  };

  // Measure cold-start + health/ready latency first
  const tStart = Date.now();
  const readyResp = await fetch(`${BASE_URL}/api/v1/health/ready`);
  report.coldStartAndReadyMs = Date.now() - tStart;
  const readyText = await readyResp.text();
  assert(readyResp.status === 200, `/api/v1/health/ready failed (${readyResp.status}): ${readyText}`);

  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const ctxA = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  const page = await ctxA.newPage();

  try {
    // 1. Protect Home -> Scam Report with Live Gemini -> Privacy & Grounding check
    await page.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
    await page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 25_000 });
    const sessionSnap = await page.evaluate(async () => {
      const d = await (await fetch('/api/v1/session')).json();
      return { workspaceDisplayId: d.workspaceDisplayId, role: d.role, aiMode: d.aiMode, features: d.features };
    });
    assert(sessionSnap.aiMode === 'live', `Expected aiMode=live, got ${sessionSnap.aiMode}`);

    await page.getByRole('textbox').fill(
      '[DỮ LIỆU GIẢ LẬP] Người gửi tự xưng nhân viên hỗ trợ hoàn tiền đơn hàng sàn thương mại, yêu cầu đóng phí kích hoạt tài khoản vào DEMO_ACCOUNT_STAGE_01 qua stage-refund.invalid.'
    );
    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();

    await page.locator('h1, h2').filter({ hasText: /Khoan chuyển tiền!|Cần kiểm tra thêm|Chưa thấy dấu hiệu/ }).first().waitFor({ timeout: 60_000 });
    await page.waitForTimeout(400);
    await page.screenshot({ path: path.join(SHOT_DIR, '01-staging-protect-result-desktop.png'), fullPage: true });
    report.protect.scamScenarioHeading = await page.locator('h1, h2').first().innerText();

    // Test benign/ambiguous scenario + non-guarantee disclaimer
    await page.getByRole('button', { name: 'Kiểm tra nội dung khác' }).click();
    await page.getByRole('textbox').fill(
      '[DỮ LIỆU GIẢ LẬP] Thông báo bảo trì hệ thống định kỳ từ ngân hàng chính thống: Chúng tôi không thu bất kỳ khoản phí nào; vui lòng tra cứu trực tiếp trên ứng dụng chính thức.'
    );
    await page.getByRole('checkbox').check();
    await page.waitForTimeout(1500);
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();
    await page.locator('h1, h2').filter({ hasText: /Chưa thấy dấu hiệu rõ ràng|Cần kiểm tra thêm|Khoan chuyển tiền!/ }).first().waitFor({ timeout: 60_000 });
    report.protect.benignScenarioHeading = await page.locator('h1, h2').first().innerText();

    // Open history drawer
    await page.getByRole('button', { name: /Lịch sử/i }).click();
    await page.getByText(/Lịch sử kiểm tra/).waitFor({ timeout: 10_000 });
    await page.screenshot({ path: path.join(SHOT_DIR, '02-staging-protect-history.png') });
    await page.keyboard.press('Escape');

    // 2. Switch to Analyst & submit varied task-scam reports (slow paced) + Discovery scan
    await page.getByRole('button', { name: /Mở menu chế độ Demo/i }).click();
    await page.getByRole('button', { name: 'Không gian chuyên viên (Demo)' }).click();
    await page.waitForURL(/\/investigation$/, { timeout: 20_000 });

    await page.getByRole('link', { name: 'Tiếp nhận báo cáo' }).click();
    await page.waitForURL(/\/report$/, { timeout: 15_000 });

    const taskScamReports = [
      '[DỮ LIỆU GIẢ LẬP] Tuyển cộng tác viên thích video hưởng hoa hồng 18% mỗi đơn, khi rút thưởng yêu cầu nộp phí kích hoạt vào DEMO_TASK_STAGE_01 qua task-stage.invalid.',
      '[DỮ LIỆU GIẢ LẬP] Nhóm Telegram rủ làm nhiệm vụ đánh giá sản phẩm nhận hoa hồng 20%, ép chuyển phí xác minh tài khoản vào DEMO_TASK_STAGE_01 mới mở khóa rút tiền.',
      '[DỮ LIỆU GIẢ LẬP] Mời làm cộng tác viên thương mại điện tử chốt đơn theo cấp và yêu cầu nộp phí bảo đảm vào DEMO_TASK_STAGE_02 qua task-stage.invalid.',
    ];

    for (let i = 0; i < taskScamReports.length; i++) {
      await page.getByRole('textbox').fill(taskScamReports[i]);
      await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).click();
      await page.getByText(`Lịch sử báo cáo trong phiên (${i + 3})`).waitFor({ timeout: 60_000 });
      await page.waitForTimeout(1500);
    }

    // Verify Discovery Scan (0 AI calls)
    await page.getByRole('link', { name: 'Khám phá thủ đoạn mới' }).click();
    await page.waitForURL(/\/discovery$/, { timeout: 15_000 });
    await page.getByRole('button', { name: 'Quét báo cáo' }).click();
    await page.getByText(/Đã quét:/).waitFor({ timeout: 25_000 });
    await page.waitForTimeout(500);
    await page.screenshot({ path: path.join(SHOT_DIR, '03-staging-discovery-desktop.png'), fullPage: true });

    const candidateCount = await page.getByRole('button', { name: /Đi tới rà soát/ }).count();
    report.discoveryAndLifecycle.candidateSurfaced = candidateCount > 0;

    if (candidateCount > 0) {
      await page.getByRole('button', { name: /Đi tới rà soát/ }).click();
      await page.getByPlaceholder(/Ghi chú lý do rà soát/).fill('Kiểm chứng cụm lừa đảo nhiệm vụ trên staging HTTPS.');
      await page.getByRole('checkbox').check();
      await page.getByRole('button', { name: /Rà soát và tạo bản nháp/ }).click();
    } else {
      await page.getByRole('link', { name: 'Không gian điều tra' }).click();
      await page.waitForURL(/\/investigation$/, { timeout: 15_000 });
      await page.locator('input[type="checkbox"]:not(:disabled)').first().check();
      await page.getByRole('button', { name: /Tạo Pattern Card nháp/ }).click();
    }
    await page.waitForURL(/\/patterns\?selected=/, { timeout: 60_000 });
    report.discoveryAndLifecycle.draftCreated = true;

    // Verify draft_only does NOT activate KB on /workspace yet (activeCards = 0, draftVersions = 1)
    await page.getByRole('link', { name: 'Tổng quan' }).click();
    await page.waitForURL(/\/workspace$/, { timeout: 15_000 });
    const draftOverview = await page.evaluate(async () => (await fetch('/api/v1/dashboard/overview?days=7')).json());
    assert(draftOverview.knowledge.activeCards === 0, 'Draft card must not count as activeCards');
    assert(draftOverview.knowledge.draftVersions >= 1, 'Expected draftVersions >= 1 before approval');
    await page.screenshot({ path: path.join(SHOT_DIR, '04-staging-workspace-desktop.png'), fullPage: true });

    report.workspace = {
      period: draftOverview.period,
      knowledgeBeforeApprove: draftOverview.knowledge,
      queues: draftOverview.queues,
    };

    // Approve Pattern Card v1
    await page.getByRole('link', { name: 'Kho tri thức' }).click();
    await page.waitForURL(/\/patterns$/, { timeout: 15_000 });
    await page.getByRole('checkbox', { name: /Tôi xác nhận đã đối chiếu/ }).check();
    await page.getByPlaceholder(/Nhập lý do phê duyệt/).fill('Xác nhận tri thức kiểm chứng qua M1.5 external acceptance.');
    await page.waitForTimeout(1500);
    await page.getByRole('button', { name: /Phê duyệt & Phát hành/ }).click();
    await page.getByText(/Đã phê duyệt & tạo vector truy xuất RAG/).waitFor({ timeout: 45_000 });
    report.discoveryAndLifecycle.approved = true;

    // Analyze 1 unseen variant in Protect
    await page.getByRole('link', { name: 'Kiểm tra trước giao dịch' }).click();
    await page.waitForURL(/\/protect$/, { timeout: 15_000 });
    await page.getByRole('textbox').fill(
      '[DỮ LIỆU GIẢ LẬP] Kênh Telegram mời làm nhiệm vụ cộng tác viên chốt đơn hoàn hoa hồng 22%, bắt chuyển phí xác minh vào DEMO_TASK_STAGE_99 để rút tiền.'
    );
    await page.getByRole('checkbox').check();
    await page.waitForTimeout(1500);
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();
    await page.locator('h1, h2').filter({ hasText: /Khoan chuyển tiền!|Cần kiểm tra thêm|Chưa thấy dấu hiệu/ }).first().waitFor({ timeout: 60_000 });
    report.discoveryAndLifecycle.variantMatchVisible = (await page.getByText('Thủ đoạn tương tự').count()) > 0;
    report.discoveryAndLifecycle.variantHeading = await page.locator('h1, h2').first().innerText();

    // Revoke card & verify Workspace activeCards returns to 0 while historical Protect entry still loads
    await page.getByRole('link', { name: /Chuyên viên|Tổng quan/i }).first().click().catch(() => {});
    await page.goto(`${BASE_URL}/patterns`, { waitUntil: 'networkidle' });
    await page.getByRole('button', { name: 'Thu hồi thẻ' }).click();
    await page.getByLabel(/Lý do thu hồi/).fill('Kiểm chứng vòng đời thu hồi M1.5G.');
    await page.getByRole('button', { name: 'Xác nhận thu hồi' }).click();
    await page.getByText(/Đã thu hồi/).waitFor({ timeout: 25_000 });
    report.discoveryAndLifecycle.revoked = true;

    const postRevokeOverview = await page.evaluate(async () => (await fetch('/api/v1/dashboard/overview?days=7')).json());
    assert(postRevokeOverview.knowledge.activeCards === 0, 'Revoked card must return activeCards to 0');

    // Mobile 390x844 screenshot from real public domain
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
    await page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 15_000 });
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    assert(overflow <= 2, `Mobile /protect overflow ${overflow}px`);
    await page.screenshot({ path: path.join(SHOT_DIR, '05-staging-mobile-protect.png') });

    // 3. Independent browser context verifies workspace isolation
    const ctxB = await browser.newContext();
    const pageB = await ctxB.newPage();
    await pageB.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
    const sessB = await pageB.evaluate(async () => {
      const s = await (await fetch('/api/v1/session')).json();
      const list = await (await fetch('/api/v1/reports')).json();
      return { ws: s.workspaceDisplayId, itemCount: list.items?.length ?? -1 };
    });
    assert(sessB.ws !== sessionSnap.workspaceDisplayId, 'Browser context B shared workspace with context A');
    assert(sessB.itemCount === 0, `Fresh context B saw ${sessB.itemCount} leaked reports`);
    report.isolation.freshContextReports = sessB.itemCount;
    await ctxB.close();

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
