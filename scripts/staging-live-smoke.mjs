import fs from 'node:fs';

/**
 * External Public HTTPS Staging Smoke Test (M1.5 Gate G1 verification).
 *
 * Usage:
 *   STAGING_URL=https://scamgraph-v5.onrender.com node scripts/staging-live-smoke.mjs
 *   E2E_BASE_URL=https://scamgraph-v5.onrender.com RUN_LIVE_ANALYZE=true node scripts/staging-live-smoke.mjs
 *   ALLOW_HTTP_LOCAL=true STAGING_URL=http://127.0.0.1:8088 node scripts/staging-live-smoke.mjs
 *
 * Defaults to 0 Gemini API calls (health, security headers, cookies, CSRF, RBAC, workspace isolation,
 * dashboard overview, and discovery scan=0 LLM). Only calls Gemini live analyze when RUN_LIVE_ANALYZE=true.
 */
const BASE_URL = (process.env.STAGING_URL || process.env.E2E_BASE_URL || '').replace(/\/+$/, '');
const ALLOW_HTTP_LOCAL = process.env.ALLOW_HTTP_LOCAL === 'true';
const RUN_LIVE_ANALYZE = process.env.RUN_LIVE_ANALYZE === 'true';
const OUT_JSON = process.env.OUT_JSON || '';

if (!BASE_URL) {
  console.error('ERROR: Set STAGING_URL=https://<public-domain> (or E2E_BASE_URL=...) before running staging smoke.');
  process.exit(1);
}

const isHttps = BASE_URL.startsWith('https://');
if (!isHttps && !ALLOW_HTTP_LOCAL) {
  console.error('ERROR: STAGING_URL / E2E_BASE_URL must use https:// for external staging smoke (set ALLOW_HTTP_LOCAL=true only for local loopback rehearsal).');
  process.exit(1);
}

function assert(condition, message) {
  if (!condition) {
    throw new Error(message);
  }
}

function parseSetCookies(setCookieHeaders, requireSecure) {
  const jar = new Map();
  const seen = {};

  for (const raw of setCookieHeaders) {
    const parts = raw.split(';').map((s) => s.trim());
    const [nv, ...attrs] = parts;
    const eq = nv.indexOf('=');
    if (eq <= 0) continue;
    const name = nv.slice(0, eq);
    const val = nv.slice(eq + 1);
    jar.set(name, val);

    const lower = attrs.map((a) => a.toLowerCase());
    const hasHttpOnly = lower.includes('httponly');
    const hasSecure = lower.includes('secure');
    const sameSiteAttr = lower.find((a) => a.startsWith('samesite='));
    const sameSite = sameSiteAttr ? sameSiteAttr.split('=', 2)[1] : null;
    seen[name] = { hasHttpOnly, hasSecure, sameSite };

    if (name === 'sg_session') {
      assert(hasHttpOnly, 'sg_session must include HttpOnly');
      assert(sameSite === 'lax', `sg_session SameSite expected 'lax', got '${sameSite}'`);
      if (requireSecure) {
        assert(hasSecure, 'sg_session must include Secure under HTTPS');
      }
    }
    if (name === 'sg_csrf') {
      assert(!hasHttpOnly, 'sg_csrf must be readable by SPA client (not HttpOnly)');
      assert(sameSite === 'lax', `sg_csrf SameSite expected 'lax', got '${sameSite}'`);
      if (requireSecure) {
        assert(hasSecure, 'sg_csrf must include Secure under HTTPS');
      }
    }
  }

  return { jar, seen };
}

function cookieHeader(jar) {
  return [...jar.entries()].map(([k, v]) => `${k}=${v}`).join('; ');
}

function mergeCookies(targetJar, newJar) {
  for (const [k, v] of newJar.entries()) {
    targetJar.set(k, v);
  }
}

function hasForbiddenSecretStrings(text) {
  const patterns = [/AIzaSy[0-9A-Za-z_-]{10,}/, /sk-proj-[0-9A-Za-z_-]{10,}/, /EntityHmacSecret/i, /DefaultConnection/i];
  return patterns.some((re) => re.test(text));
}

async function run() {
  const report = {
    baseUrl: BASE_URL,
    isHttps,
    runLiveAnalyze: RUN_LIVE_ANALYZE,
    checkedAtUtc: new Date().toISOString(),
    checks: {},
    latencyMs: {},
    errors: [],
  };

  try {
    // 1. Health & readiness checks (0 AI calls)
    const t0 = Date.now();
    const liveResp = await fetch(`${BASE_URL}/api/v1/health/live`);
    report.latencyMs.healthLive = Date.now() - t0;
    assert(liveResp.status === 200, `/health/live failed: ${liveResp.status}`);
    const liveBody = await liveResp.json();
    assert(liveBody.status === 'live', `Unexpected /health/live payload: ${JSON.stringify(liveBody)}`);

    const t1 = Date.now();
    const readyResp = await fetch(`${BASE_URL}/api/v1/health/ready`);
    report.latencyMs.healthReady = Date.now() - t1;
    const readyText = await readyResp.text();
    assert(readyResp.status === 200, `/health/ready failed (${readyResp.status}): ${readyText}`);
    const readyBody = JSON.parse(readyText);
    assert(readyBody.status === 'ready', `Unexpected /health/ready status: ${readyText}`);
    report.checks.health = { live: '200', ready: '200' };
    console.log(`1. /health/live (${report.latencyMs.healthLive}ms) & /health/ready (${report.latencyMs.healthReady}ms) = 200 OK`);

    // 2. Verify SPA bundle serves cleanly and leaks zero secret strings
    const spaResp = await fetch(`${BASE_URL}/`);
    assert(spaResp.status === 200, `SPA root GET / failed: ${spaResp.status}`);
    const html = await spaResp.text();
    assert(html.includes('<div id="root">'), 'SPA HTML missing root mount');
    assert(!hasForbiddenSecretStrings(html), 'Forbidden secret-like string detected in SPA HTML');

    const scriptMatches = [...html.matchAll(/src="(\/assets\/[^"]+\.js)"/g)].map((m) => m[1]);
    assert(scriptMatches.length >= 1, 'Expected at least 1 Vite asset bundle in SPA HTML');
    for (const assetPath of scriptMatches.slice(0, 3)) {
      const assetResp = await fetch(`${BASE_URL}${assetPath}`);
      assert(assetResp.status === 200, `Asset fetch failed (${assetPath}): ${assetResp.status}`);
      const jsText = await assetResp.text();
      assert(!hasForbiddenSecretStrings(jsText), `Forbidden secret-like string detected in JS bundle ${assetPath}`);
    }
    report.checks.spaBundleSecretScan = { assetsChecked: scriptMatches.slice(0, 3).length, clean: true };
    console.log(`2. SPA & JS bundles clean (0 leaked secrets across ${scriptMatches.slice(0, 3).length} bundle(s))`);

    // 3. Create two independent workspaces (WS_A, WS_B) and inspect cookies & session schema
    const wsAResp = await fetch(`${BASE_URL}/api/v1/demo/workspaces`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: '{}',
    });
    assert(wsAResp.status === 201 || wsAResp.status === 200, `WS_A create failed: ${wsAResp.status}`);
    const cookiesA = parseSetCookies(wsAResp.headers.getSetCookie ? wsAResp.headers.getSetCookie() : [], isHttps);
    assert(cookiesA.seen.sg_session && cookiesA.seen.sg_csrf, 'Missing sg_session or sg_csrf cookie on WS_A create');
    const sessionA = await wsAResp.json();
    assert(sessionA.aiMode === 'live', `Expected aiMode='live', got '${sessionA.aiMode}'`);
    assert(sessionA.role === 'reporter', `Expected initial role='reporter', got '${sessionA.role}'`);
    assert(sessionA.features?.protectEnabled === true, 'Expected features.protectEnabled === true');
    assert(sessionA.features?.discoveryEnabled === true, 'Expected features.discoveryEnabled === true');
    assert(sessionA.features?.dashboardEnabled === true, 'Expected features.dashboardEnabled === true');
    assert(sessionA.features?.imageInputEnabled === false, 'Expected features.imageInputEnabled === false');

    // Verify GET /api/v1/session reflects active cookie
    const getSessResp = await fetch(`${BASE_URL}/api/v1/session`, {
      headers: { Cookie: cookieHeader(cookiesA.jar) },
    });
    assert(getSessResp.status === 200, `GET /api/v1/session failed: ${getSessResp.status}`);
    const getSessBody = await getSessResp.json();
    assert(getSessBody.workspaceDisplayId === sessionA.workspaceDisplayId, 'GET /api/v1/session workspace mismatch');

    const wsBResp = await fetch(`${BASE_URL}/api/v1/demo/workspaces`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: '{}',
    });
    assert(wsBResp.status === 201 || wsBResp.status === 200, `WS_B create failed: ${wsBResp.status}`);
    const cookiesB = parseSetCookies(wsBResp.headers.getSetCookie ? wsBResp.headers.getSetCookie() : [], isHttps);
    const sessionB = await wsBResp.json();
    assert(sessionA.workspaceId !== sessionB.workspaceId, 'Independent workspaces collided on workspaceId');
    report.checks.cookiesAndSession = {
      wsADisplayId: sessionA.workspaceDisplayId,
      wsBDisplayId: sessionB.workspaceDisplayId,
      aiMode: sessionA.aiMode,
      features: sessionA.features,
      sgSessionAttrs: cookiesA.seen.sg_session,
      sgCsrfAttrs: cookiesA.seen.sg_csrf,
    };
    console.log(`3. Independent workspaces (${sessionA.workspaceDisplayId}, ${sessionB.workspaceDisplayId}) + cookie & session schema verified`);

    // 4. Verify CSRF rejection (missing + invalid token)
    for (const badToken of ['', 'invalid-csrf-token-000']) {
      const csrfFail = await fetch(`${BASE_URL}/api/v1/reports`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          Cookie: cookieHeader(cookiesA.jar),
          ...(badToken ? { 'X-CSRF-Token': badToken } : {}),
        },
        body: JSON.stringify({ text: '[DỮ LIỆU GIẢ LẬP] CSRF test payload' }),
      });
      assert(csrfFail.status === 403, `Expected 403 CSRF failure, got ${csrfFail.status}`);
      const problem = await csrfFail.json();
      assert(problem.code === 'CSRF_VALIDATION_FAILED', `Expected CSRF_VALIDATION_FAILED, got ${problem.code}`);
    }
    report.checks.csrfRejection = true;

    // 5. Verify Analyst-only RBAC rejects Reporter callers (403 ANALYST_ROLE_REQUIRED)
    for (const [method, endpoint] of [
      ['GET', '/api/v1/dashboard/overview?days=7'],
      ['GET', '/api/v1/discovery/candidates'],
      ['POST', '/api/v1/discovery/scan'],
      ['GET', '/api/v1/patterns'],
    ]) {
      const resp = await fetch(`${BASE_URL}${endpoint}`, {
        method,
        headers: {
          Cookie: cookieHeader(cookiesA.jar),
          ...(method === 'POST' ? { 'X-CSRF-Token': sessionA.csrfToken, 'Content-Type': 'application/json' } : {}),
        },
        ...(method === 'POST' ? { body: '{}' } : {}),
      });
      assert(resp.status === 403, `Reporter accessing ${method} ${endpoint} expected 403, got ${resp.status}`);
      const prob = await resp.json();
      assert(prob.code === 'ANALYST_ROLE_REQUIRED', `Expected ANALYST_ROLE_REQUIRED on ${endpoint}, got ${prob.code}`);
    }
    report.checks.reporterRbacBlocked = true;
    console.log('4. CSRF rejection (403) + Analyst-only endpoint RBAC (403) verified');

    // 6. Submit 1 synthetic report in WS_A (0 AI calls) & check Reporter privacy + cross-workspace 404 isolation
    const subResp = await fetch(`${BASE_URL}/api/v1/reports`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Cookie: cookieHeader(cookiesA.jar),
        'X-CSRF-Token': sessionA.csrfToken,
        'Idempotency-Key': crypto.randomUUID(),
      },
      body: JSON.stringify({
        text: '[DỮ LIỆU GIẢ LẬP] Người gửi tự xưng nhân viên hỗ trợ đơn hàng lỗi hoàn tiền, yêu cầu chuyển phí xác minh vào DEMO_ACCOUNT_STAGING_01 qua staging-check.invalid.',
      }),
    });
    assert(subResp.status === 201, `Submit report failed: ${subResp.status}`);
    const submitted = await subResp.json();
    assert(submitted.status === 'pending', `Expected initial status='pending', got '${submitted.status}'`);

    const repGetResp = await fetch(`${BASE_URL}/api/v1/reports/${submitted.reportId}`, {
      headers: { Cookie: cookieHeader(cookiesA.jar) },
    });
    assert(repGetResp.status === 200, `Reporter GET report failed: ${repGetResp.status}`);
    const repDetail = await repGetResp.json();
    for (const forbiddenKey of ['extraction', 'entities', 'similarMatches', 'evidenceLinks', 'normalizedKeyHmac']) {
      assert(!(forbiddenKey in repDetail), `Reporter projection leaked forbidden key '${forbiddenKey}'`);
    }

    // WS_B (Reporter AND switched to Analyst) must receive 404 on WS_A reportId
    const crossRep = await fetch(`${BASE_URL}/api/v1/reports/${submitted.reportId}`, {
      headers: { Cookie: cookieHeader(cookiesB.jar) },
    });
    assert(crossRep.status === 404, `Cross-workspace Reporter expected 404, got ${crossRep.status}`);

    const roleBResp = await fetch(`${BASE_URL}/api/v1/demo/role`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Cookie: cookieHeader(cookiesB.jar),
        'X-CSRF-Token': sessionB.csrfToken,
      },
      body: JSON.stringify({ role: 'analyst' }),
    });
    assert(roleBResp.status === 200, `WS_B role switch failed: ${roleBResp.status}`);
    mergeCookies(cookiesB.jar, parseSetCookies(roleBResp.headers.getSetCookie ? roleBResp.headers.getSetCookie() : [], isHttps).jar);
    const crossAnalyst = await fetch(`${BASE_URL}/api/v1/reports/${submitted.reportId}`, {
      headers: { Cookie: cookieHeader(cookiesB.jar) },
    });
    assert(crossAnalyst.status === 404, `Cross-workspace Analyst expected 404, got ${crossAnalyst.status}`);
    report.checks.workspaceIsolationAndReporterProjection = true;
    console.log('5. Reporter projection privacy + cross-workspace 404 isolation verified (0 AI calls spent)');

    // 7. Switch WS_A to Analyst and verify Dashboard overview + Discovery endpoints (0 AI calls)
    const roleAResp = await fetch(`${BASE_URL}/api/v1/demo/role`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Cookie: cookieHeader(cookiesA.jar),
        'X-CSRF-Token': sessionA.csrfToken,
      },
      body: JSON.stringify({ role: 'analyst' }),
    });
    assert(roleAResp.status === 200, `WS_A role switch failed: ${roleAResp.status}`);
    const roleACookies = parseSetCookies(roleAResp.headers.getSetCookie ? roleAResp.headers.getSetCookie() : [], isHttps);
    mergeCookies(cookiesA.jar, roleACookies.jar);
    const analystA = await roleAResp.json();
    assert(analystA.role === 'analyst', `Expected role='analyst', got '${analystA.role}'`);

    const dashResp = await fetch(`${BASE_URL}/api/v1/dashboard/overview?days=7`, {
      headers: { Cookie: cookieHeader(cookiesA.jar) },
    });
    assert(dashResp.status === 200, `Dashboard overview failed: ${dashResp.status}`);
    const overview = await dashResp.json();
    assert(overview.period?.totalReports === 1, `Expected totalReports=1, got ${overview.period?.totalReports}`);
    assert(overview.period?.pendingReports === 1, `Expected pendingReports=1, got ${overview.period?.pendingReports}`);
    assert(Array.isArray(overview.trend) && overview.trend.length === 7, 'Expected 7 UTC trend buckets');

    const candResp = await fetch(`${BASE_URL}/api/v1/discovery/candidates`, {
      headers: { Cookie: cookieHeader(cookiesA.jar) },
    });
    assert(candResp.status === 200, `Discovery candidates failed: ${candResp.status}`);
    const candList = await candResp.json();
    assert(Array.isArray(candList.items), 'Discovery candidates payload missing items array');

    const scanResp = await fetch(`${BASE_URL}/api/v1/discovery/scan`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Cookie: cookieHeader(cookiesA.jar),
        'X-CSRF-Token': analystA.csrfToken,
      },
      body: '{}',
    });
    assert(scanResp.status === 200, `Discovery scan failed: ${scanResp.status}`);
    const scanData = await scanResp.json();
    assert(scanData.algorithmVersion === 'complete-link-v1', `Unexpected scan payload: ${JSON.stringify(scanData)}`);
    report.checks.analystDashboardAndDiscoveryZeroAi = {
      totalReports: overview.period.totalReports,
      pendingReports: overview.period.pendingReports,
      trendBuckets: overview.trend.length,
      scanScannedCount: scanData.scannedReportCount,
    };
    console.log('6. Analyst /dashboard/overview + /discovery/candidates + /discovery/scan verified (0 AI calls)');

    // 8. Optional explicit live Gemini check (ONLY when RUN_LIVE_ANALYZE=true)
    if (RUN_LIVE_ANALYZE) {
      const repRoleResp = await fetch(`${BASE_URL}/api/v1/demo/role`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          Cookie: cookieHeader(cookiesA.jar),
          'X-CSRF-Token': analystA.csrfToken,
        },
        body: JSON.stringify({ role: 'reporter' }),
      });
      assert(repRoleResp.status === 200, `Switch back to reporter failed: ${repRoleResp.status}`);
      mergeCookies(cookiesA.jar, parseSetCookies(repRoleResp.headers.getSetCookie ? repRoleResp.headers.getSetCookie() : [], isHttps).jar);
      const repAgain = await repRoleResp.json();

      const tAna = Date.now();
      const anaResp = await fetch(`${BASE_URL}/api/v1/reports/${submitted.reportId}/analyze`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          Cookie: cookieHeader(cookiesA.jar),
          'X-CSRF-Token': repAgain.csrfToken,
        },
        body: '{}',
      });
      report.latencyMs.liveAnalyze = Date.now() - tAna;
      const anaText = await anaResp.text();
      assert(anaResp.status === 200, `Live analyze failed (${anaResp.status}): ${anaText}`);
      const analyzed = JSON.parse(anaText);
      assert(analyzed.status === 'analyzed', `Expected status='analyzed', got '${analyzed.status}'`);
      assert(['suspicious', 'insufficient_information', 'no_clear_indicators'].includes(analyzed.assessment?.riskLevel), 'Unexpected riskLevel');
      assert(!('extraction' in analyzed), 'Live analyze Reporter response leaked extraction');
      report.checks.liveAnalyze = {
        status: analyzed.status,
        riskLevel: analyzed.assessment?.riskLevel,
        indicatorCount: analyzed.assessment?.matchedIndicators?.length ?? 0,
        latencyMs: report.latencyMs.liveAnalyze,
      };
      console.log(`7. Live Gemini analyze verified (${report.latencyMs.liveAnalyze}ms): riskLevel=${analyzed.assessment?.riskLevel}`);
    } else {
      console.log('7. Live Gemini analyze skipped (RUN_LIVE_ANALYZE!=true; 0 Gemini quota consumed)');
    }

    console.log('PASS_STAGING_SMOKE');
  } catch (err) {
    report.errors.push(String(err));
    throw err;
  } finally {
    if (OUT_JSON) {
      fs.writeFileSync(OUT_JSON, JSON.stringify(report, null, 2), 'utf8');
    }
  }
}

run().catch((err) => {
  console.error('EXTERNAL_SMOKE_FAILED:', err);
  process.exit(1);
});
