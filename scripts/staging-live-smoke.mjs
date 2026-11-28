/**
 * External Public HTTPS Staging Smoke Test (M1.5 Gate G1 verification).
 * Usage:
 *   STAGING_URL=https://scamgraph-staging.example.com node scripts/staging-live-smoke.mjs
 * Zero secrets required; uses only public synthetic test data and verifies:
 *   1. /api/v1/health/live & /api/v1/health/ready return HTTP 200
 *   2. Workspace cookie Set-Cookie contains HttpOnly + Secure under HTTPS
 *   3. /api/v1/session confirms aiMode === 'live'
 *   4. One synthetic /protect submit+analyze executes end-to-end against live provider
 *   5. /api/v1/dashboard/overview?days=7 succeeds as Analyst without provider errors
 */
const STAGING_URL = (process.env.STAGING_URL || '').replace(/\/+$/, '');
if (!STAGING_URL || !STAGING_URL.startsWith('https://')) {
  console.error('ERROR: Set STAGING_URL=https://<public-domain> before running external staging smoke.');
  process.exit(1);
}

function parseCookies(setCookieHeaders) {
  const jar = new Map();
  let sawSecureSession = false;
  let sawHttpOnlySession = false;
  let sawSecureCsrf = false;

  for (const raw of setCookieHeaders) {
    const parts = raw.split(';').map((s) => s.trim());
    const [nv, ...attrs] = parts;
    const eq = nv.indexOf('=');
    if (eq <= 0) continue;
    const name = nv.slice(0, eq);
    const val = nv.slice(eq + 1);
    jar.set(name, val);
    const lowerAttrs = attrs.map((a) => a.toLowerCase());
    if (name === 'sg_session') {
      sawSecureSession = lowerAttrs.includes('secure');
      sawHttpOnlySession = lowerAttrs.includes('httponly');
    }
    if (name === 'sg_csrf') {
      sawSecureCsrf = lowerAttrs.includes('secure');
    }
  }

  return { jar, sawSecureSession, sawHttpOnlySession, sawSecureCsrf };
}

function cookieHeader(jar) {
  return [...jar.entries()].map(([k, v]) => `${k}=${v}`).join('; ');
}

async function run() {
  const liveResp = await fetch(`${STAGING_URL}/api/v1/health/live`);
  if (liveResp.status !== 200) throw new Error(`/health/live failed: ${liveResp.status}`);
  console.log('1. /health/live = 200 OK');

  const readyResp = await fetch(`${STAGING_URL}/api/v1/health/ready`);
  if (readyResp.status !== 200) {
    throw new Error(`/health/ready failed: ${readyResp.status} ${await readyResp.text()}`);
  }
  console.log('2. /health/ready = 200 OK');

  const wsResp = await fetch(`${STAGING_URL}/api/v1/demo/workspaces`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: '{}',
  });
  if (wsResp.status !== 201 && wsResp.status !== 200) {
    throw new Error(`POST /demo/workspaces failed: ${wsResp.status}`);
  }
  const setCookies = wsResp.headers.getSetCookie ? wsResp.headers.getSetCookie() : [];
  const parsed = parseCookies(setCookies);
  if (!parsed.sawHttpOnlySession || !parsed.sawSecureSession || !parsed.sawSecureCsrf) {
    throw new Error(
      `Cookie security attributes check failed: httpOnly=${parsed.sawHttpOnlySession}, secureSession=${parsed.sawSecureSession}, secureCsrf=${parsed.sawSecureCsrf}`
    );
  }
  const session = await wsResp.json();
  if (session.aiMode !== 'live') {
    throw new Error(`Expected aiMode='live' on staging, got '${session.aiMode}'`);
  }
  console.log(`3. Workspace ${session.workspaceDisplayId} created (Secure+HttpOnly cookies verified, aiMode=live)`);

  let csrf = session.csrfToken;
  const subResp = await fetch(`${STAGING_URL}/api/v1/reports`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      Cookie: cookieHeader(parsed.jar),
      'X-CSRF-Token': csrf,
      'Idempotency-Key': crypto.randomUUID(),
    },
    body: JSON.stringify({
      text: '[DỮ LIỆU GIẢ LẬP] Người gửi tự xưng nhân viên hỗ trợ đơn hàng lỗi hoàn tiền, yêu cầu chuyển phí xác minh vào DEMO_ACCOUNT_STAGING_01 qua staging-check.invalid.',
    }),
  });
  if (!subResp.ok) throw new Error(`Submit report failed: ${subResp.status}`);
  const submitted = await subResp.json();

  const anaResp = await fetch(`${STAGING_URL}/api/v1/reports/${submitted.reportId}/analyze`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      Cookie: cookieHeader(parsed.jar),
      'X-CSRF-Token': csrf,
    },
    body: '{}',
  });
  if (!anaResp.ok) throw new Error(`Live analyze failed: ${anaResp.status} ${await anaResp.text()}`);
  const analyzed = await anaResp.json();
  console.log(`4. Live inference OK: status=${analyzed.status}, riskLevel=${analyzed.assessment?.riskLevel}`);

  const roleResp = await fetch(`${STAGING_URL}/api/v1/demo/role`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      Cookie: cookieHeader(parsed.jar),
      'X-CSRF-Token': csrf,
    },
    body: JSON.stringify({ role: 'analyst' }),
  });
  if (!roleResp.ok) throw new Error(`Role switch failed: ${roleResp.status}`);
  const roleCookies = roleResp.headers.getSetCookie ? roleResp.headers.getSetCookie() : [];
  const updated = parseCookies(roleCookies);
  for (const [k, v] of updated.jar.entries()) parsed.jar.set(k, v);
  const analystSess = await roleResp.json();
  csrf = analystSess.csrfToken;

  const dashResp = await fetch(`${STAGING_URL}/api/v1/dashboard/overview?days=7`, {
    headers: { Cookie: cookieHeader(parsed.jar) },
  });
  if (!dashResp.ok) throw new Error(`Dashboard overview failed: ${dashResp.status}`);
  const overview = await dashResp.json();
  console.log(`5. Dashboard overview OK: totalReports=${overview.period?.totalReports}, queues=${JSON.stringify(overview.queues)}`);
  console.log('PASS_LIVE_EXTERNAL_SMOKE');
}

run().catch((err) => {
  console.error('EXTERNAL_SMOKE_FAILED:', err);
  process.exit(1);
});
