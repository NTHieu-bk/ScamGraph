import fs from 'node:fs';
import path from 'node:path';
import { chromium } from '../src/scamgraph-web/node_modules/@playwright/test/index.mjs';

/**
 * Minimal Live Public Acceptance Runner for ScamGraph V5 (Final Release Closure).
 *
 * Explicit Opt-In Required:
 *   CONFIRM_LIVE_ACCEPTANCE=true STAGING_URL=https://scamgraph-v5.onrender.com node scripts/v5-final-public-acceptance.mjs
 *
 * Constraints:
 * - Zero cookies/CSRF/session tokens or secret env values written to stdout or JSON artifact.
 * - Strict status model: overallStatus is PASS ONLY when ALL 6 mandatory checks are PASS.
 * - Any quota block / unexecuted required check marks overallStatus = BLOCKED_BY_QUOTA (exit 2).
 */
const CONFIRM_LIVE = process.env.CONFIRM_LIVE_ACCEPTANCE === 'true';
if (!CONFIRM_LIVE) {
  console.error(
    JSON.stringify(
      {
        overallStatus: 'NOT_RUN_OPT_IN_REQUIRED',
        detail: 'Explicit opt-in required: set CONFIRM_LIVE_ACCEPTANCE=true before invoking live AI acceptance.',
      },
      null,
      2
    )
  );
  process.exit(2);
}

const BASE_URL = (process.env.STAGING_URL || 'https://scamgraph-v5.onrender.com').replace(/\/+$/, '');
const ALLOW_HTTP_LOCAL = process.env.ALLOW_HTTP_LOCAL === 'true';
const STAMP = new Date().toISOString().replace(/[:.]/g, '-').slice(0, 19) + 'Z';
const SHOT_DIR = path.resolve(process.cwd(), 'docs/screenshots/v5-final');
const OUT_JSON = process.env.OUT_JSON || `docs/evidence/v5-public-acceptance-${STAMP}.sanitized.json`;
const FIXTURE_PNG = path.resolve(process.cwd(), 'tests/fixtures/synthetic_chat_scam.png');
const AI_PACING_MS = 5000;

const REQUIRED_CHECKS = [
  'health_ready_branding_headers',
  'protect_entry_and_flags',
  'guided_demo_zero_ai_workspace_and_discovery',
  'closed_loop_draft_approve_step7_rag_and_revoke_live',
  'm5_native_multimodal_protect_live',
  'workspace_isolation_and_csrf_live',
];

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

async function postJsonWithCsrfSafe(page, url, body) {
  return page.evaluate(
    async ({ target, payload }) => {
      const cookiePair = document.cookie
        .split(';')
        .map((c) => c.trim())
        .find((c) => c.startsWith('sg_csrf='));
      const csrf = cookiePair ? decodeURIComponent(cookiePair.slice('sg_csrf='.length)) : '';
      const resp = await fetch(target, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          'X-CSRF-Token': csrf,
        },
        body: JSON.stringify(payload),
      });
      const text = await resp.text();
      let json = null;
      try {
        json = JSON.parse(text);
      } catch {
        json = null;
      }
      return { ok: resp.ok, status: resp.status, json, rawSnippet: text.slice(0, 240) };
    },
    { target: url, payload: body }
  );
}

async function ensureRole(page, role) {
  const sess = await fetchJsonSafe(page, '/api/v1/session');
  if (sess.ok && sess.json?.role === role) return sess.json;
  const switched = await postJsonWithCsrfSafe(page, '/api/v1/demo/role', { role });
  assert(switched.ok, `Failed switching demo role to ${role} (${switched.status}): ${switched.rawSnippet}`);
  return switched.json;
}

function isQuotaErrorText(text) {
  return /429|GLOBAL_DAILY|AI_QUOTA|RATE_LIMIT|RESOURCE_EXHAUSTED/i.test(text || '');
}

async function run() {
  const report = {
    baseUrl: BASE_URL,
    executedAtUtc: new Date().toISOString(),
    overallStatus: 'NOT_RUN',
    coldStartOrWarmReadyMs: null,
    checks: Object.fromEntries(REQUIRED_CHECKS.map((k) => [k, { status: 'NOT_RUN' }])),
    deferredResearch: {
      status: 'DEFERRED_BY_OWNER',
      reason: 'Owner Product Completion Mode directive stopped academic benchmarks, stability repetitions, and threshold sweeps.',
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
    // 2. Landing + Unified Composer + Flags + Mobile Overflow (0 AI calls)
    await page.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
    await page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 30_000 });

    const sessionSnap = await fetchJsonSafe(page, '/api/v1/session');
    assert(sessionSnap.ok, `/api/v1/session failed (${sessionSnap.status})`);
    const features = sessionSnap.json?.features || {};
    assert(sessionSnap.json?.aiMode === 'live', `Expected aiMode=live, got ${sessionSnap.json?.aiMode}`);
    assert(features.imageInputEnabled === true, `Expected features.imageInputEnabled=true on Render, got ${features.imageInputEnabled}`);
    assert(features.legacyImageOcrEndpointEnabled === false, `Expected features.legacyImageOcrEndpointEnabled=false, got ${features.legacyImageOcrEndpointEnabled}`);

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

    // 4. Closed Loop: Draft -> Approve PAT-002 -> Step 7 Exact Citation -> Revoke -> Historical Preservation + Post-Revoke Exclusion
    try {
      await page.getByPlaceholder(/Cụm 3 báo cáo cùng mô thức/).fill('Xác nhận cụm eSIM 5G mới phát hiện trên public Render V5.');
      await page.locator('#discovery-review-actions input[type="checkbox"]').check();
      await page.getByRole('button', { name: 'Rà soát và tạo bản nháp' }).click();
      await page.waitForURL(/\/patterns\?selected=/, { timeout: 60_000 });

      const patternUrl = new URL(page.url());
      const approvedPatternId = patternUrl.searchParams.get('selected');
      assert(Boolean(approvedPatternId), `Missing selected patternId in URL: ${page.url()}`);

      await page.waitForTimeout(AI_PACING_MS);
      await page.getByLabel(/Tôi xác nhận đã đối chiếu các báo cáo nguồn/).check();
      await page.getByPlaceholder(/Nhập lý do phê duyệt/).fill('Phê duyệt thẻ eSIM từ public live acceptance.');
      await page.getByRole('button', { name: /Phê duyệt & Phát hành v1/ }).click();
      await page.getByText(/Đã phê duyệt & tạo vector truy xuất RAG/).waitFor({ timeout: 60_000 });
      await page.screenshot({ path: path.join(SHOT_DIR, '05-patterns-approved-pat002.png'), fullPage: true });
      report.screenshots.push('docs/screenshots/v5-final/05-patterns-approved-pat002.png');

      // Inspect exact approved card code and activeVersionId via authorized API
      const patDetailSnap = await fetchJsonSafe(page, `/api/v1/patterns/${approvedPatternId}`);
      assert(patDetailSnap.ok, `GET /api/v1/patterns/${approvedPatternId} failed (${patDetailSnap.status})`);
      const approvedCode = patDetailSnap.json?.code;
      const activeVersionId = patDetailSnap.json?.activeVersionId;
      assert(Boolean(approvedCode) && Boolean(activeVersionId), 'Missing code or activeVersionId on approved card');

      await page.waitForTimeout(AI_PACING_MS);
      await page.getByRole('listitem').filter({ hasText: /7\. Thử biến thể mới trên Protect/ }).click();
      await page.waitForURL(/\/protect/, { timeout: 15_000 });
      await page.getByRole('checkbox').check();
      await page.getByTestId('composer-submit-button').click();
      await page.locator('h1, h2').filter({ hasText: /Khoan chuyển tiền!/ }).first().waitFor({ timeout: 60_000 });
      await page.getByRole('heading', { name: 'Thủ đoạn tương tự' }).waitFor({ timeout: 15_000 });
      await page.screenshot({ path: path.join(SHOT_DIR, '06-guided-step7-rag-match.png'), fullPage: true });
      report.screenshots.push('docs/screenshots/v5-final/06-guided-step7-rag-match.png');

      // Verify exact newly approved Pattern Card citation on the Step 7 report via Analyst API
      await ensureRole(page, 'analyst');
      const reportsAfterStep7 = await fetchJsonSafe(page, '/api/v1/reports?pageSize=20');
      assert(reportsAfterStep7.ok, 'Failed listing reports after Step 7');
      const step7Item = (reportsAfterStep7.json?.items || []).find((r) => !(r.idempotencyKey || '').startsWith('guided-demo-v5-'));
      const step7ReportId = step7Item?.reportId || reportsAfterStep7.json?.items?.[0]?.reportId;
      assert(Boolean(step7ReportId), 'Missing Step 7 reportId');

      const step7Detail = await fetchJsonSafe(page, `/api/v1/reports/${step7ReportId}`);
      assert(step7Detail.ok, `Failed fetching Step 7 report detail (${step7Detail.status})`);
      const preRevokeCitations = step7Detail.json?.assessment?.patternCitations || [];
      const exactPreCite = preRevokeCitations.find((c) => c.patternId === approvedPatternId || c.patternCode === approvedCode);
      assert(
        Boolean(exactPreCite) && exactPreCite.cardCurrentStatus === 'active',
        `Expected active citation for ${approvedCode} (${approvedPatternId}), got: ${JSON.stringify(preRevokeCitations)}`
      );

      // Revoke the newly approved card
      const revokeRes = await postJsonWithCsrfSafe(page, `/api/v1/patterns/${approvedPatternId}/revoke`, {
        activeVersionId,
        reason: 'Kiểm chứng thu hồi tri thức và loại khỏi RAG trên public acceptance.',
      });
      assert(revokeRes.ok && revokeRes.json?.status === 'revoked', `Revoke failed (${revokeRes.status}): ${revokeRes.rawSnippet}`);

      // Verify historical citation preserved with cardCurrentStatus = 'revoked'
      const step7AfterRevoke = await fetchJsonSafe(page, `/api/v1/reports/${step7ReportId}`);
      assert(step7AfterRevoke.ok, 'Failed re-fetching Step 7 report detail after revoke');
      const historicalCite = (step7AfterRevoke.json?.assessment?.patternCitations || []).find(
        (c) => c.patternId === approvedPatternId || c.patternCode === approvedCode
      );
      assert(
        Boolean(historicalCite) && historicalCite.cardCurrentStatus === 'revoked',
        `Expected preserved historical citation with cardCurrentStatus=revoked, got: ${JSON.stringify(step7AfterRevoke.json?.assessment?.patternCitations)}`
      );

      // Post-revoke variant: submit a second unseen eSIM message and confirm revoked card is NOT retrieved/cited
      await page.waitForTimeout(AI_PACING_MS);
      await page.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
      const postRevokeText =
        '[DỮ LIỆU GIẢ LẬP] Tin nhắn tự xưng bộ phận kỹ thuật viễn thông thông báo khóa SIM 2 chiều sau 1 giờ nếu không chuyển phí kích hoạt eSIM 5G vào DEMO_ACCOUNT_POST_REV_01 qua esim-verify-post.invalid.';
      await page.getByTestId('composer-text-input').fill(postRevokeText);
      await page.getByRole('checkbox').check();
      await page.getByTestId('composer-submit-button').click();
      await page.locator('h1, h2').filter({ hasText: /Khoan chuyển tiền!|Cần kiểm tra thêm/ }).first().waitFor({ timeout: 60_000 });

      await ensureRole(page, 'analyst');
      const reportsAfterPostRev = await fetchJsonSafe(page, '/api/v1/reports?pageSize=20');
      assert(reportsAfterPostRev.ok, 'Failed listing reports after post-revoke check');
      const postRevReportId = reportsAfterPostRev.json?.items?.[0]?.reportId;
      assert(Boolean(postRevReportId) && postRevReportId !== step7ReportId, 'Expected new reportId for post-revoke check');

      const postRevDetail = await fetchJsonSafe(page, `/api/v1/reports/${postRevReportId}`);
      assert(postRevDetail.ok, 'Failed fetching post-revoke report detail');
      const postRevCitations = postRevDetail.json?.assessment?.patternCitations || [];
      const revokedLeakedInRag = postRevCitations.some((c) => c.patternId === approvedPatternId || c.patternCode === approvedCode);
      assert(!revokedLeakedInRag, `Revoked card ${approvedCode} still appeared in post-revoke citations!`);

      recordCheck(report, 'closed_loop_draft_approve_step7_rag_and_revoke_live', 'PASS', {
        approvedPatternCode: approvedCode,
        preRevokeCitedStatus: exactPreCite.cardCurrentStatus,
        historicalPostRevokeStatus: historicalCite.cardCurrentStatus,
        postRevokeExcludedRevokedCard: !revokedLeakedInRag,
        postRevokeRemainingCitationCodes: postRevCitations.map((c) => c.patternCode),
      });
    } catch (err) {
      const alertText = await page.locator('[role="alert"]').allInnerTexts().catch(() => []);
      const joined = `${err?.message || err} ${alertText.join(' ')}`;
      const status = isQuotaErrorText(joined) ? 'BLOCKED_BY_QUOTA' : 'FAIL';
      recordCheck(report, 'closed_loop_draft_approve_step7_rag_and_revoke_live', status, { error: joined.slice(0, 300) });
      if (status === 'FAIL') report.errors.push(joined.slice(0, 300));
    }

    await page.waitForTimeout(AI_PACING_MS);

    // 5. Native Multimodal Chat Live Path: Attach PNG AND User Context -> Single-submit /api/v1/protect/submit -> Verify text_and_image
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
        const userContextText =
          '[DỮ LIỆU GIẢ LẬP] Người tự xưng nhân viên hỗ trợ gửi ảnh chụp màn hình này và giục chuyển khoản gấp, hãy kiểm tra giúp tôi.';
        await page.getByTestId('composer-text-input').fill(userContextText);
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

        const mmList = await fetchJsonSafe(page, '/api/v1/reports?pageSize=20');
        assert(mmList.ok, 'Failed listing reports after multimodal submit');
        const mmReportId = mmList.json?.items?.[0]?.reportId;
        assert(Boolean(mmReportId), 'Missing multimodal reportId');
        const mmDetail = await fetchJsonSafe(page, `/api/v1/reports/${mmReportId}`);
        assert(mmDetail.ok, `Failed fetching multimodal report detail (${mmDetail.status})`);
        assert(
          mmDetail.json?.assessment?.inputModality === 'text_and_image',
          `Expected inputModality=text_and_image, got ${mmDetail.json?.assessment?.inputModality}`
        );

        recordCheck(report, 'm5_native_multimodal_protect_live', 'PASS', {
          nativeMultimodalSubmitEndpoint: '/api/v1/protect/submit',
          legacyImageExtractCalls,
          inputModality: mmDetail.json?.assessment?.inputModality,
          protectHeading: protectHeadingFromImage,
        });
      } finally {
        page.off('request', reqListener);
      }
    } catch (err) {
      const alertText = await page.locator('[role="alert"]').allInnerTexts().catch(() => []);
      const joined = `${err?.message || err} ${alertText.join(' ')}`;
      const status = isQuotaErrorText(joined) ? 'BLOCKED_BY_QUOTA' : 'FAIL';
      recordCheck(report, 'm5_native_multimodal_protect_live', status, { error: joined.slice(0, 300) });
      if (status === 'FAIL') report.errors.push(joined.slice(0, 300));
    }

    const wsAReports = await fetchJsonSafe(page, '/api/v1/reports');
    assert(wsAReports.ok, 'Failed fetching WS_FINAL reports for isolation check');
    const reportIdA = wsAReports.json?.items?.[0]?.reportId;
    assert(Boolean(reportIdA), 'Missing reportIdA from Context A; cannot skip cross-workspace check');

    // 6. Isolation & Guard Checks on fresh workspace WS_ISO (0 AI calls)
    const ctxB = await browser.newContext({ viewport: { width: 1440, height: 900 } });
    const pageB = await ctxB.newPage();
    try {
      await pageB.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
      await pageB.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 20_000 });
      const wsBReports = await fetchJsonSafe(pageB, '/api/v1/reports');
      assert(wsBReports.ok && (wsBReports.json?.totalCount ?? -1) === 0, `Expected 0 reports in WS_ISO, got ${wsBReports.status}`);

      const cross = await fetchJsonSafe(pageB, `/api/v1/reports/${reportIdA}`);
      assert(cross.status === 404, `Expected 404 for cross-workspace report read, got ${cross.status}`);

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
        crossWorkspaceReadStatus: cross.status,
        missingCsrfStatus: noCsrfStatus,
      });
    } finally {
      await ctxB.close();
    }
  } catch (err) {
    const msg = String(err?.message || err);
    report.errors.push(msg);
    if (isQuotaErrorText(msg)) {
      for (const key of REQUIRED_CHECKS) {
        if (report.checks[key].status === 'NOT_RUN') {
          report.checks[key] = { status: 'BLOCKED_BY_QUOTA', error: msg.slice(0, 240) };
        }
      }
    }
  } finally {
    await browser.close();
  }

  // Strictly compute final overallStatus from all mandatory checks
  const statuses = REQUIRED_CHECKS.map((k) => report.checks[k]?.status || 'NOT_RUN');
  if (statuses.some((s) => s === 'FAIL') || report.errors.length > 0) {
    report.overallStatus = 'FAIL';
  } else if (statuses.some((s) => s === 'BLOCKED_BY_QUOTA' || s === 'NOT_RUN')) {
    report.overallStatus = 'BLOCKED_BY_QUOTA';
  } else if (statuses.every((s) => s === 'PASS')) {
    report.overallStatus = 'PASS';
  } else {
    report.overallStatus = 'FAIL';
  }

  fs.writeFileSync(OUT_JSON, JSON.stringify(report, null, 2));
  console.log(JSON.stringify(report, null, 2));

  if (report.overallStatus === 'FAIL') process.exit(1);
  if (report.overallStatus === 'BLOCKED_BY_QUOTA') process.exit(2);
}

run().catch((err) => {
  console.error(err);
  process.exit(1);
});
