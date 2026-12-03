import fs from 'node:fs';
import path from 'node:path';
import { chromium } from '../src/scamgraph-web/node_modules/@playwright/test/index.mjs';

/**
 * Minimal Live Public Acceptance Runner for ScamGraph V5 (Product Completion Mode).
 *
 * Usage:
 *   STAGING_URL=https://scamgraph-v5.onrender.com OUT_JSON=docs/evidence/v5-final-public-acceptance.sanitized.json node scripts/v5-final-public-acceptance.mjs
 *
 * Constraints:
 * - Zero cookies/CSRF/session tokens or secret env values written to stdout or JSON artifact.
 * - Minimal Gemini Free Tier calls (5 user actions total, paced >= 5000ms apart).
 * - Explicit status model: PASS | FAIL | BLOCKED_BY_QUOTA | NOT_RUN | DEFERRED_BY_OWNER.
 */
const BASE_URL = (process.env.STAGING_URL || 'https://scamgraph-v5.onrender.com').replace(/\/+$/, '');
const ALLOW_HTTP_LOCAL = process.env.ALLOW_HTTP_LOCAL === 'true';
const SHOT_DIR = path.resolve(process.cwd(), 'docs/screenshots/v5-final');
const OUT_JSON = process.env.OUT_JSON || 'docs/evidence/v5-final-public-acceptance.sanitized.json';
const FIXTURE_PNG = path.resolve(process.cwd(), 'tests/fixtures/synthetic_chat_scam.png');
const AI_PACING_MS = 5000;

if (!BASE_URL.startsWith('https://') && !ALLOW_HTTP_LOCAL) {
  console.error('ERROR: STAGING_URL must start with https:// (set ALLOW_HTTP_LOCAL=true only for localhost rehearsal).');
  process.exit(1);
}

fs.mkdirSync(SHOT_DIR, { recursive: true });
fs.mkdirSync(path.dirname(OUT_JSON), { recursive: true });

function assert(cond, msg) {
  if (!cond) throw new Error(msg);
}

function recordCheck(report, name, status, details = {}) {
  report.checks[name] = { status, ...details };
}

async function fetchJsonSafe(page, url) {
  return page.evaluate(async (target) => {
    const resp = await fetch(target);
    const text = await resp.text();
    let json = null;
    try {
      json = JSON.parse(text);
    } catch {
      json = null;
    }
    return { ok: resp.ok, status: resp.status, json, rawSnippet: text.slice(0, 240) };
  }, url);
}

function isQuotaErrorText(text) {
  return /429|GLOBAL_DAILY|AI_QUOTA|RATE_LIMIT|RESOURCE_EXHAUSTED/i.test(text || '');
}

async function run() {
  const report = {
    baseUrl: BASE_URL,
    executedAtUtc: new Date().toISOString(),
    overallStatus: 'PASS',
    coldStartOrWarmReadyMs: null,
    checks: {},
    deferredResearch: {
      status: 'DEFERRED_BY_OWNER',
      reason: 'Owner Product Completion Mode directive stopped large academic benchmarks, stability repetitions, and threshold sweeps.',
    },
    screenshots: [],
    errors: [],
  };

  // 1. Live Health, Ready, Favicon & Security Headers (0 AI calls)
  const t0 = Date.now();
  const liveResp = await fetch(`${BASE_URL}/api/v1/health/live`);
  const readyResp = await fetch(`${BASE_URL}/api/v1/health/ready`);
  report.coldStartOrWarmReadyMs = Date.now() - t0;
  const readyText = await readyResp.text();

  const htmlResp = await fetch(`${BASE_URL}/protect`);
  const htmlText = await htmlResp.text();
  const favResp = await fetch(`${BASE_URL}/favicon.svg`);

  const healthOk =
    liveResp.status === 200 &&
    readyResp.status === 200 &&
    htmlResp.status === 200 &&
    htmlText.includes('ScamGraph') &&
    favResp.status === 200 &&
    readyResp.headers.get('x-content-type-options') === 'nosniff' &&
    readyResp.headers.get('x-frame-options') === 'DENY';

  recordCheck(report, 'health_ready_branding_headers', healthOk ? 'PASS' : 'FAIL', {
    liveStatus: liveResp.status,
    readyStatus: readyResp.status,
    faviconStatus: favResp.status,
    hasTitle: /<title>.*ScamGraph.*<\/title>/i.test(htmlText),
    readyLatencyMs: report.coldStartOrWarmReadyMs,
  });
  assert(healthOk, `/api/v1/health/ready or branding probe failed: ready=${readyResp.status} body=${readyText}`);

  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const ctxA = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  const page = await ctxA.newPage();

  try {
    // 2. Landing + Guided Entry + Mobile Overflow (0 AI calls)
    await page.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
    await page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 30_000 });

    const sessionSnap = await fetchJsonSafe(page, '/api/v1/session');
    assert(sessionSnap.ok, `/api/v1/session failed (${sessionSnap.status})`);
    const features = sessionSnap.json?.features || {};
    assert(sessionSnap.json?.aiMode === 'live', `Expected aiMode=live, got ${sessionSnap.json?.aiMode}`);
    assert(features.imageInputEnabled === true, `Expected features.imageInputEnabled=true on Render, got ${features.imageInputEnabled}`);

    await page.screenshot({ path: path.join(SHOT_DIR, '01-protect-home-desktop.png'), fullPage: true });
    report.screenshots.push('docs/screenshots/v5-final/01-protect-home-desktop.png');

    await page.setViewportSize({ width: 390, height: 844 });
    await page.waitForTimeout(250);
    const mobileOverflowHome = await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth + 1);
    await page.screenshot({ path: path.join(SHOT_DIR, '02-protect-home-mobile.png'), fullPage: true });
    report.screenshots.push('docs/screenshots/v5-final/02-protect-home-mobile.png');
    await page.setViewportSize({ width: 1440, height: 900 });

    recordCheck(report, 'protect_entry_and_flags', !mobileOverflowHome ? 'PASS' : 'FAIL', {
      aiMode: sessionSnap.json?.aiMode,
      features,
      mobileOverflow: mobileOverflowHome,
      workspaceDisplayId: sessionSnap.json?.workspaceDisplayId,
    });

    // 3. Guided Demo: Load 15-report pre-analyzed sample -> Workspace Overview -> Discovery Scan (0 AI calls!)
    await page.getByRole('button', { name: /Khám phá vụ việc mẫu/i }).click();
    await page.waitForURL(/\/workspace$/, { timeout: 25_000 });
    await page.getByTestId('guided-journey-bar').waitFor({ timeout: 15_000 });
    await page.getByText(/Những việc cần chú ý/).waitFor({ timeout: 20_000 });

    const overviewSnap = await fetchJsonSafe(page, '/api/v1/dashboard/overview?days=7');
    assert(overviewSnap.ok, `/api/v1/dashboard/overview failed (${overviewSnap.status})`);
    await page.screenshot({ path: path.join(SHOT_DIR, '03-workspace-guided-overview.png'), fullPage: true });
    report.screenshots.push('docs/screenshots/v5-final/03-workspace-guided-overview.png');

    await page.getByRole('link', { name: 'Khám phá thủ đoạn mới' }).click();
    await page.waitForURL(/\/discovery$/, { timeout: 15_000 });
    await page.getByRole('button', { name: 'Quét báo cáo' }).click();
    await page.getByText(/Đề xuất mới:/).waitFor({ timeout: 30_000 });

    const candListSnap = await fetchJsonSafe(page, '/api/v1/discovery/candidates?status=pending_review');
    assert(candListSnap.ok, `/api/v1/discovery/candidates failed (${candListSnap.status})`);
    const candidates = candListSnap.json?.items ?? [];
    assert(candidates.length >= 1, 'Expected >= 1 novel Discovery candidate after Guided Demo load');

    const esimItem = page.locator('li, [role="button"], button').filter({ hasText: /eSIM/i }).first();
    if (await esimItem.isVisible().catch(() => false)) {
      await esimItem.click();
    }
    await page.waitForTimeout(300);
    await page.screenshot({ path: path.join(SHOT_DIR, '04-discovery-novel-esim.png'), fullPage: true });
    report.screenshots.push('docs/screenshots/v5-final/04-discovery-novel-esim.png');

    recordCheck(report, 'guided_demo_zero_ai_workspace_and_discovery', 'PASS', {
      totalReportsInPeriod: overviewSnap.json?.period?.totalReports,
      activeCards: overviewSnap.json?.knowledge?.activeCards,
      pendingDiscoveryCandidates: candidates.length,
      topCandidateCoverageStatus: candidates[0]?.coverageStatus,
      topCandidateBestSim: candidates[0]?.bestPatternSimilarity,
    });

    // 4. Create Draft + Approve PAT-002 + Step 7 Unseen eSIM Protect RAG Match (3 paced AI calls)
    try {
      await page.getByPlaceholder(/Cụm 3 báo cáo cùng mô thức/).fill('Xác nhận cụm eSIM 5G mới phát hiện trên public Render V5.');
      await page.locator('#discovery-review-actions input[type="checkbox"]').check();
      await page.getByRole('button', { name: 'Rà soát và tạo bản nháp' }).click();
      await page.waitForURL(/\/patterns\?selected=/, { timeout: 60_000 });

      await page.waitForTimeout(AI_PACING_MS);
      await page.getByLabel(/Tôi xác nhận đã đối chiếu các báo cáo nguồn/).check();
      await page.getByPlaceholder(/Nhập lý do phê duyệt/).fill('Phê duyệt thẻ eSIM từ public live acceptance.');
      await page.getByRole('button', { name: /Phê duyệt & Phát hành v1/ }).click();
      await page.getByText(/Đã phê duyệt & tạo vector truy xuất RAG/).waitFor({ timeout: 60_000 });
      await page.screenshot({ path: path.join(SHOT_DIR, '05-patterns-approved-pat002.png'), fullPage: true });
      report.screenshots.push('docs/screenshots/v5-final/05-patterns-approved-pat002.png');

      await page.waitForTimeout(AI_PACING_MS);
      await page.getByRole('listitem').filter({ hasText: /7\. Thử biến thể mới trên Protect/ }).click();
      await page.waitForURL(/\/protect/, { timeout: 15_000 });
      await page.getByRole('checkbox').check();
      await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();
      await page.locator('h1, h2').filter({ hasText: /Khoan chuyển tiền!/ }).first().waitFor({ timeout: 60_000 });
      await page.getByRole('heading', { name: 'Thủ đoạn tương tự' }).waitFor({ timeout: 15_000 });
      await page.screenshot({ path: path.join(SHOT_DIR, '06-guided-step7-rag-match.png'), fullPage: true });
      report.screenshots.push('docs/screenshots/v5-final/06-guided-step7-rag-match.png');

      recordCheck(report, 'closed_loop_draft_approve_step7_rag_live', 'PASS', {
        firstCandSummary: candidates[0]?.summary?.slice(0, 120),
        ragSectionVisible: true,
      });
    } catch (err) {
      const alertText = await page.locator('[role="alert"]').allInnerTexts().catch(() => []);
      const joined = `${err?.message || err} ${alertText.join(' ')}`;
      const status = isQuotaErrorText(joined) ? 'BLOCKED_BY_QUOTA' : 'FAIL';
      recordCheck(report, 'closed_loop_draft_approve_step7_rag_live', status, { error: joined.slice(0, 260) });
      if (status === 'FAIL') report.overallStatus = 'FAIL';
    }

    await page.waitForTimeout(AI_PACING_MS);

    // 5. Native Multimodal Chat Live Path: Attach PNG + user context in unified composer -> Single-submit /api/v1/protect/submit -> Protect result (0 legacy OCR calls!)
    try {
      let legacyImageExtractCalls = 0;
      let nativeProtectSubmitCalls = 0;
      const reqListener = (req) => {
        if (req.url().includes('/api/v1/inputs/image/extract')) legacyImageExtractCalls += 1;
        if (req.url().includes('/api/v1/protect/submit')) nativeProtectSubmitCalls += 1;
      };
      page.on('request', reqListener);
      try {
        await page.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
        await page.getByTestId('protect-image-file-input').setInputFiles(FIXTURE_PNG);
        await page.getByTestId('composer-image-preview').waitFor({ timeout: 10_000 });
        await page.screenshot({ path: path.join(SHOT_DIR, '07-unified-composer-with-image.png'), fullPage: true });
        report.screenshots.push('docs/screenshots/v5-final/07-unified-composer-with-image.png');

        await page.getByRole('checkbox').check();
        await page.getByTestId('composer-submit-button').click();
        await page.locator('h1, h2').filter({ hasText: /Khoan chuyển tiền!|Cần kiểm tra thêm/ }).first().waitFor({ timeout: 75_000 });
        const protectHeadingFromImage = await page.locator('h1, h2').first().innerText();
        await page.screenshot({ path: path.join(SHOT_DIR, '08-protect-result-from-image.png'), fullPage: true });
        report.screenshots.push('docs/screenshots/v5-final/08-protect-result-from-image.png');

        assert(nativeProtectSubmitCalls >= 1, 'Expected at least 1 call to /api/v1/protect/submit');
        assert(legacyImageExtractCalls === 0, `Expected 0 legacy /api/v1/inputs/image/extract calls, got ${legacyImageExtractCalls}`);

        recordCheck(report, 'm5_native_multimodal_protect_live', 'PASS', {
          nativeMultimodalSubmitEndpoint: '/api/v1/protect/submit',
          legacyImageExtractCalls,
          protectHeading: protectHeadingFromImage,
        });
      } finally {
        page.off('request', reqListener);
      }
    } catch (err) {
      const alertText = await page.locator('[role="alert"]').allInnerTexts().catch(() => []);
      const joined = `${err?.message || err} ${alertText.join(' ')}`;
      const status = isQuotaErrorText(joined) ? 'BLOCKED_BY_QUOTA' : 'FAIL';
      recordCheck(report, 'm5_native_multimodal_protect_live', status, { error: joined.slice(0, 260) });
      if (status === 'FAIL') report.overallStatus = 'FAIL';
    }

    const wsAReports = await fetchJsonSafe(page, '/api/v1/reports');
    const reportIdA = wsAReports.json?.items?.[0]?.reportId;

    // 6. Isolation & Guard Checks on fresh workspace WS_ISO (0 AI calls)
    const ctxB = await browser.newContext({ viewport: { width: 1440, height: 900 } });
    const pageB = await ctxB.newPage();
    try {
      await pageB.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
      await pageB.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 20_000 });
      const wsBReports = await fetchJsonSafe(pageB, '/api/v1/reports');
      assert(wsBReports.ok && (wsBReports.json?.totalCount ?? -1) === 0, `Expected 0 reports in WS_ISO, got ${wsBReports.status}`);

      let crossReadStatus = null;
      if (reportIdA) {
        const cross = await fetchJsonSafe(pageB, `/api/v1/reports/${reportIdA}`);
        crossReadStatus = cross.status;
        assert(cross.status === 404, `Expected 404 for cross-workspace report read, got ${cross.status}`);
      }

      const noCsrfStatus = await pageB.evaluate(async () => {
        const resp = await fetch('/api/v1/reports', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ text: 'test without csrf' }),
        });
        return resp.status;
      });
      assert(noCsrfStatus === 403, `Expected 403 without CSRF header, got ${noCsrfStatus}`);

      recordCheck(report, 'workspace_isolation_and_csrf_live', 'PASS', {
        wsBReportCount: wsBReports.json?.totalCount,
        crossWorkspaceReadStatus: crossReadStatus,
        missingCsrfStatus: noCsrfStatus,
      });
    } finally {
      await ctxB.close();
    }
  } catch (err) {
    report.overallStatus = 'FAIL';
    report.errors.push(String(err?.message || err));
  } finally {
    await browser.close();
  }

  fs.writeFileSync(OUT_JSON, JSON.stringify(report, null, 2));
  console.log(JSON.stringify(report, null, 2));
  if (report.overallStatus === 'FAIL') {
    process.exit(1);
  }
}

run().catch((err) => {
  console.error(err);
  process.exit(1);
});
