import fs from 'node:fs';
import path from 'node:path';
import { chromium } from '../src/scamgraph-web/node_modules/@playwright/test/index.mjs';

/**
 * Reproducible M4 Fraud Intelligence Workspace Live Demo Runner.
 * Usage:
 *   BASE_URL=http://127.0.0.1:8088 node scripts/reproduce-m4-workspace-demo.mjs
 * Requires synthetic data only; reads no .env secrets.
 */
const BASE_URL = process.env.BASE_URL || 'http://127.0.0.1:8088';
const SHOT_DIR = path.resolve(process.cwd(), 'docs/screenshots/v5-workspace');
const OUT_JSON = process.env.OUT_JSON || '';

fs.mkdirSync(SHOT_DIR, { recursive: true });

const results = {
  baseUrl: BASE_URL,
  session: null,
  emptyOverview: null,
  populatedOverview: null,
  errors: [],
};

const browser = await chromium.launch({ channel: 'msedge', headless: true });
const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
const page = await context.newPage();

try {
  page.on('response', async (resp) => {
    try {
      const url = resp.url();
      if (url.includes('/api/v1/dashboard/overview') && resp.status() === 200) {
        const data = await resp.json();
        if (data.period?.totalReports === 0) {
          results.emptyOverview = data;
        } else {
          results.populatedOverview = data;
        }
      }
    } catch {
      // ignore
    }
  });

  await page.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
  await page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 20_000 });
  results.session = await page.evaluate(async () => (await fetch('/api/v1/session')).json());

  await page.getByRole('button', { name: /Mở menu chế độ Demo/i }).click();
  await page.getByRole('button', { name: 'Không gian chuyên viên (Demo)' }).click();
  await page.waitForURL(/\/investigation$/, { timeout: 15_000 });

  await page.getByRole('link', { name: 'Tổng quan' }).click();
  await page.waitForURL(/\/workspace$/, { timeout: 15_000 });
  await page.getByText(/Workspace hiện chưa có dữ liệu báo cáo giả lập/).waitFor({ timeout: 15_000 });
  await page.waitForTimeout(400);
  await page.screenshot({ path: path.join(SHOT_DIR, '01-workspace-empty-desktop.png'), fullPage: true });

  await page.getByRole('link', { name: 'Tiếp nhận báo cáo' }).click();
  await page.waitForURL(/\/report$/, { timeout: 15_000 });

  const liveReports = [
    '[DỮ LIỆU GIẢ LẬP] Thông báo tuyển cộng tác viên làm nhiệm vụ thích video chốt đơn ảo thưởng hoa hồng 15%, yêu cầu chuyển phí kích hoạt vào DEMO_ACCOUNT_M4_01 mới cho rút tiền.',
    '[DỮ LIỆU GIẢ LẬP] Nhóm Telegram rủ làm nhiệm vụ cộng tác viên đánh giá sản phẩm hưởng hoa hồng 20% mỗi đơn, khi rút tiền hệ thống báo lỗi ép nộp phí xác minh vào DEMO_ACCOUNT_M4_01.',
    '[DỮ LIỆU GIẢ LẬP] Tin nhắn mời làm cộng tác viên thương mại điện tử, chốt đơn nhận hoa hồng theo cấp và bắt nộp phí bảo đảm vào tài khoản DEMO_ACCOUNT_M4_03 qua m4-task.invalid.',
    '[DỮ LIỆU GIẢ LẬP] Cuộc gọi tự xưng cán bộ điều tra thông báo tài khoản liên quan đường dây rửa tiền, yêu cầu chuyển tiền xác minh vào DEMO_POLICE_M4_01 và giữ bí mật tuyệt đối.',
    '[DỮ LIỆU GIẢ LẬP] Tin nhắn giả mạo đơn vị vận chuyển báo đơn hàng bị lỗi hoàn tiền, yêu cầu truy cập m4-refund.invalid và nộp phí xác thực vào tài khoản DEMO_REFUND_M4_01 để nhận lại tiền.',
    '[DỮ LIỆU GIẢ LẬP] Thông báo bảo trì hệ thống định kỳ và biên lai giao dịch định kỳ hợp lệ: Đơn vị hỗ trợ không thu bất kỳ khoản phí nào; vui lòng tra cứu trực tiếp trên ứng dụng chính thức.',
  ];

  for (let i = 0; i < liveReports.length; i++) {
    await page.getByRole('textbox').fill(liveReports[i]);
    await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).click();
    await page.getByText(`Lịch sử báo cáo trong phiên (${i + 1})`).waitFor({ timeout: 45_000 });
    await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).waitFor({ timeout: 45_000 });
    await page.waitForTimeout(700);
  }

  await page.evaluate(async () => {
    const sess = await (await fetch('/api/v1/session')).json();
    await fetch('/api/v1/reports', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'X-CSRF-Token': sess.csrfToken,
        'Idempotency-Key': crypto.randomUUID(),
      },
      body: JSON.stringify({
        text: '[DỮ LIỆU GIẢ LẬP] Tin nhắn mời đầu tư lợi nhuận cam kết 40%/tuần qua m4-invest.invalid chờ chuyên viên phân tích.',
      }),
    });
  });

  // Step A: Run M3 Discovery scan first so the 3-report task-scam cluster is surfaced as pending_review
  await page.getByRole('link', { name: 'Khám phá thủ đoạn mới' }).click();
  await page.waitForURL(/\/discovery$/, { timeout: 15_000 });
  await page.getByRole('button', { name: 'Quét báo cáo' }).click();
  await page.getByText(/Đã quét:/).waitFor({ timeout: 25_000 });
  await page.getByRole('button', { name: /Đi tới rà soát/ }).waitFor({ timeout: 15_000 });
  await page.waitForTimeout(500);
  await page.screenshot({ path: path.join(SHOT_DIR, '03-discovery-analyst-layout.png'), fullPage: true });

  // Step B: Investigation screenshot + create & approve PAT-001 from police impersonation report (enabled index 2)
  await page.getByRole('link', { name: 'Không gian điều tra' }).click();
  await page.waitForURL(/\/investigation$/, { timeout: 15_000 });
  await page.getByText(/Hàng đợi hồ sơ/).waitFor({ timeout: 15_000 });
  await page.waitForTimeout(500);
  await page.screenshot({ path: path.join(SHOT_DIR, '04-investigation-analyst-layout.png'), fullPage: true });

  await page.locator('input[type="checkbox"]:not(:disabled)').nth(2).check();
  await page.getByRole('button', { name: /Tạo Pattern Card nháp/ }).click();
  await page.waitForURL(/\/patterns\?selected=/, { timeout: 45_000 });
  await page.getByRole('checkbox', { name: /Tôi xác nhận đã đối chiếu/ }).check();
  await page.getByPlaceholder(/Nhập lý do phê duyệt/).fill('Đã kiểm chứng đối chiếu kịch bản giả mạo cán bộ điều tra M4.');
  await page.getByRole('button', { name: /Phê duyệt & Phát hành/ }).click();
  await page.getByText(/Đã phê duyệt & tạo vector truy xuất RAG/).waitFor({ timeout: 30_000 });

  // Step C: Create PAT-002 draft_only from refund scam report (enabled index 1) without touching discovery cluster
  await page.getByRole('link', { name: 'Không gian điều tra' }).click();
  await page.waitForURL(/\/investigation$/, { timeout: 15_000 });
  await page.getByText(/Hàng đợi hồ sơ/).waitFor({ timeout: 15_000 });
  await page.locator('input[type="checkbox"]:not(:disabled)').nth(1).check();
  await page.getByRole('button', { name: /Tạo Pattern Card nháp/ }).click();
  await page.waitForURL(/\/patterns\?selected=/, { timeout: 45_000 });
  await page.waitForTimeout(600);
  await page.screenshot({ path: path.join(SHOT_DIR, '05-patterns-analyst-layout.png'), fullPage: true });

  // Step D: Populated /workspace overview (active card + draft card + discovery review + evidence review + pending report)
  await page.getByRole('link', { name: 'Tổng quan' }).click();
  await page.waitForURL(/\/workspace$/, { timeout: 15_000 });
  await page.getByText(/Những việc cần chú ý/).waitFor({ timeout: 15_000 });
  await page.waitForTimeout(600);
  await page.screenshot({ path: path.join(SHOT_DIR, '02-workspace-populated-desktop.png'), fullPage: true });

  await page.setViewportSize({ width: 390, height: 844 });
  await page.waitForTimeout(300);
  await page.getByRole('button', { name: 'Mở menu điều hướng' }).click();
  await page.getByRole('link', { name: 'Kho tri thức' }).waitFor({ timeout: 10_000 });
  await page.waitForTimeout(400);
  await page.screenshot({ path: path.join(SHOT_DIR, '06-mobile-analyst-drawer.png') });

  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
  await page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 15_000 });
  await page.waitForTimeout(400);
  await page.screenshot({ path: path.join(SHOT_DIR, '07-protect-consumer-regression.png'), fullPage: true });
} catch (err) {
  results.errors.push(String(err));
  throw err;
} finally {
  if (OUT_JSON) {
    fs.writeFileSync(OUT_JSON, JSON.stringify(results, null, 2), 'utf8');
  } else {
    console.log(JSON.stringify({
      session: results.session ? { aiMode: results.session.aiMode, features: results.session.features } : null,
      emptyTotal: results.emptyOverview?.period?.totalReports,
      populatedPeriod: results.populatedOverview?.period,
      populatedQueues: results.populatedOverview?.queues,
      errors: results.errors,
    }, null, 2));
  }
  await browser.close();
}
