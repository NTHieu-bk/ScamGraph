import fs from 'node:fs';
import path from 'node:path';
import { chromium } from '../src/scamgraph-web/node_modules/@playwright/test/index.mjs';

/**
 * Reproducible M3 Emerging Scam Discovery Live Demo Runner.
 * Usage:
 *   BASE_URL=http://127.0.0.1:8088 node scripts/reproduce-m3-discovery-demo.mjs
 * Requires synthetic test data only; reads no .env secrets.
 */
const BASE_URL = process.env.BASE_URL || 'http://127.0.0.1:8088';
const SHOT_DIR = path.resolve(process.cwd(), 'docs/screenshots/v5-discovery');
const OUT_JSON = process.env.OUT_JSON || '';

fs.mkdirSync(SHOT_DIR, { recursive: true });

const results = {
  baseUrl: BASE_URL,
  session: null,
  submittedReports: [],
  scanResponse: null,
  candidateDetail: null,
  createdPatternId: null,
  approvedProtectMatch: null,
  errors: [],
};

const browser = await chromium.launch({ channel: 'msedge', headless: true });
const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
const page = await context.newPage();

try {
  page.on('response', async (resp) => {
    try {
      const url = resp.url();
      if (url.endsWith('/api/v1/discovery/scan') && resp.status() === 200) {
        results.scanResponse = await resp.json();
      } else if (
        url.includes('/api/v1/discovery/candidates/') &&
        !url.endsWith('/dismiss') &&
        !url.endsWith('/create-draft') &&
        resp.status() === 200
      ) {
        results.candidateDetail = await resp.json();
      }
    } catch {
      // ignore non-JSON or consumed bodies
    }
  });

  await page.goto(`${BASE_URL}/protect`, { waitUntil: 'networkidle' });
  await page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' }).waitFor({ timeout: 20_000 });

  const sessionInfo = await page.evaluate(async () => {
    const r = await fetch('/api/v1/session');
    return r.json();
  });
  results.session = {
    workspaceDisplayId: sessionInfo.workspaceDisplayId,
    role: sessionInfo.role,
    aiMode: sessionInfo.aiMode,
    features: sessionInfo.features,
  };

  await page.getByRole('button', { name: /Mở menu chế độ Demo/i }).click();
  await page.getByRole('button', { name: 'Không gian chuyên viên (Demo)' }).click();
  await page.waitForURL(/\/investigation$/, { timeout: 15_000 });

  await page.getByRole('link', { name: 'Khám phá thủ đoạn mới' }).click();
  await page.waitForURL(/\/discovery$/, { timeout: 15_000 });
  await page.getByText(/Chưa có đề xuất khám phá nào/).waitFor({ timeout: 15_000 });
  await page.screenshot({ path: path.join(SHOT_DIR, '01-discovery-empty.png'), fullPage: true });

  await page.getByRole('link', { name: 'Tiếp nhận báo cáo' }).click();
  await page.waitForURL(/\/report$/, { timeout: 15_000 });

  const syntheticTexts = [
    '[DỮ LIỆU GIẢ LẬP] Thông báo tuyển cộng tác viên làm nhiệm vụ nhấn thích video và chốt đơn ảo trên app thưởng hoa hồng 15%. Sau 2 đơn đầu, quản lý nhóm yêu cầu chuyển khoản nạp phí kích hoạt gói VIP vào tài khoản DEMO_TASK_LIVE_01 mới cho rút tiền gốc lẫn hoa hồng.',
    '[DỮ LIỆU GIẢ LẬP] Người rủ vào nhóm Telegram làm nhiệm vụ cộng tác viên đánh giá sản phẩm để hưởng hoa hồng 20% mỗi đơn. Khi rút tiền thưởng, hệ thống báo lỗi và ép chuyển thêm phí xác minh tài khoản vào DEMO_TASK_LIVE_02 để mở băng rút vốn.',
    '[DỮ LIỆU GIẢ LẬP] Tin nhắn mời làm cộng tác viên thương mại điện tử, thao tác chốt đơn nhận hoa hồng theo cấp độ. Để nhận khoản hoàn trả và hoa hồng, người tham gia bị yêu cầu nộp phí bảo đảm vào tài khoản DEMO_TASK_LIVE_03 qua task-portal-live.invalid.',
    '[DỮ LIỆU GIẢ LẬP] Cuộc gọi tự xưng cán bộ công an thông báo căn cước liên quan vụ án rửa tiền, yêu cầu chuyển toàn bộ tiền tiết kiệm vào tài khoản tạm giữ DEMO_POLICE_LIVE_01 để xác minh.',
    '[DỮ LIỆU GIẢ LẬP] Thông báo tự động từ ứng dụng ngân hàng chính thức: Tài khoản của bạn vừa nhận chuyển khoản 500.000 đồng. Ngân hàng không yêu cầu nộp phí hay gửi mã OTP.',
  ];

  for (let i = 0; i < syntheticTexts.length; i++) {
    await page.getByRole('textbox').fill(syntheticTexts[i]);
    await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).click();
    await page.getByText(`Lịch sử báo cáo trong phiên (${i + 1})`).waitFor({ timeout: 45_000 });
    await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).waitFor({ timeout: 45_000 });
    results.submittedReports.push({ index: i + 1, status: 'completed' });
    await page.waitForTimeout(800);
  }

  await page.getByRole('link', { name: 'Khám phá thủ đoạn mới' }).click();
  await page.waitForURL(/\/discovery$/, { timeout: 15_000 });
  await page.getByRole('button', { name: 'Quét báo cáo' }).click();
  await page.getByText(/Đã quét:/).waitFor({ timeout: 25_000 });
  await page.waitForTimeout(600);
  await page.screenshot({ path: path.join(SHOT_DIR, '02-discovery-scan-results.png'), fullPage: false });

  if (results.scanResponse && results.scanResponse.candidateIds?.length > 0) {
    await page.getByText('Báo cáo đại diện').waitFor({ timeout: 15_000 });
    await page.screenshot({ path: path.join(SHOT_DIR, '03-discovery-candidate-detail.png'), fullPage: true });

    await page
      .getByPlaceholder(/Cụm 3 báo cáo cùng mô thức/)
      .fill('Live Gemini M3: Xác nhận cụm CTV nhiệm vụ đòi nộp phí kích hoạt để mở bản nháp.');
    await page.getByLabel(/Tôi đã đối chiếu bằng chứng trích dẫn nguồn/).check();
    await page.getByRole('button', { name: 'Rà soát và tạo bản nháp' }).click();
    await page.waitForURL(/\/patterns\?selected=/, { timeout: 45_000 });
    await page.waitForTimeout(800);

    const patUrl = new URL(page.url());
    results.createdPatternId = patUrl.searchParams.get('selected');
    await page.screenshot({ path: path.join(SHOT_DIR, '04-discovery-created-draft-pattern.png'), fullPage: true });

    await page.getByLabel(/Tôi xác nhận đã đối chiếu các báo cáo nguồn/).check();
    await page
      .getByPlaceholder(/Nhập lý do phê duyệt/)
      .fill('Live Gemini M3: Phê duyệt Pattern Card mới khám phá từ cụm báo cáo.');
    await page.getByRole('button', { name: /Phê duyệt & Phát hành v1/ }).click();
    await page.getByText(/Đã phê duyệt & tạo vector truy xuất RAG/).waitFor({ timeout: 45_000 });

    await page.getByRole('button', { name: 'Người báo cáo' }).click();
    await page.waitForURL(/\/report$/, { timeout: 15_000 });
    await page.getByRole('link', { name: 'Kiểm tra trước giao dịch' }).click();
    await page.waitForURL(/\/protect$/, { timeout: 15_000 });

    await page
      .getByRole('textbox')
      .fill(
        '[DỮ LIỆU GIẢ LẬP] Đối tượng mời làm cộng tác viên chốt đơn hoàn hoa hồng 18%, sau khi làm 1 đơn nhỏ liền ép nạp phí giải ngân vào tài khoản DEMO_TASK_VARIANT_99 mới cho rút tiền.'
      );
    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();
    await page.getByRole('heading', { name: 'Khoan chuyển tiền!' }).waitFor({ timeout: 45_000 });
    await page.waitForTimeout(500);
    await page.evaluate(() => window.scrollTo(0, 0));
    await page.screenshot({ path: path.join(SHOT_DIR, '05-protect-matched-discovered-pattern.png'), fullPage: true });
    results.approvedProtectMatch = await page.locator('main').innerText();
  }
} catch (err) {
  results.errors.push(String(err));
  throw err;
} finally {
  if (OUT_JSON) {
    fs.writeFileSync(OUT_JSON, JSON.stringify(results, null, 2), 'utf8');
  } else {
    console.log(JSON.stringify({
      session: results.session,
      scanResponse: results.scanResponse,
      createdPatternId: results.createdPatternId,
      errors: results.errors,
    }, null, 2));
  }
  await browser.close();
}
