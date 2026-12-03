import { expect, test } from '../../src/scamgraph-web/node_modules/@playwright/test';
import fs from 'node:fs';
import path from 'node:path';

const SHOT_DIR = path.resolve(process.cwd(), '../../docs/screenshots/v5-ux');

async function assertNoHorizontalOverflow(page: import('../../src/scamgraph-web/node_modules/@playwright/test').Page) {
  const diff = await page.evaluate(
    () => document.documentElement.scrollWidth - document.documentElement.clientWidth
  );
  expect(diff).toBeLessThanOrEqual(1);
}

test.describe('ScamGraph V5 M2.1 — Consumer UX E2E, Breakpoints & Visual QA', () => {
  test('Full consumer journey: Protect Home -> Analyzing -> Result -> Demo Menu -> Analyst Approval -> Knowledge Match -> History -> Provider Failure -> Reset', async ({
    page,
  }) => {
    fs.mkdirSync(SHOT_DIR, { recursive: true });

    // 1. Desktop 1440x900 Protect Home (State A)
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto('/');
    await expect(page).toHaveURL(/\/protect$/);
    await expect(page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Kiểm tra với AI' })).toBeVisible();
    await assertNoHorizontalOverflow(page);

    await page.screenshot({ path: path.join(SHOT_DIR, '01-home-desktop-viewport.png') });
    await page.screenshot({ path: path.join(SHOT_DIR, '01-home-desktop-full.png'), fullPage: true });

    // 2. Unchecked consent gate & non-auto-submit sample click
    await page.getByRole('button', { name: 'Yêu cầu nộp phí hoàn tiền' }).click();
    await expect(page.getByRole('textbox')).toHaveValue(/DEMO_ACCOUNT_REFUND_01/);
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();
    await expect(page.getByRole('alert')).toContainText(/xác nhận/i);

    // 3. Submit suspicious scenario -> State C replaces input form
    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();

    await expect(page.getByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeVisible({
      timeout: 20_000,
    });
    await expect(page.getByText('Có dấu hiệu lừa đảo')).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Bạn nên làm gì ngay?' })).toBeVisible();
    await expect(page.getByText('Lời mời hoàn tiền')).toBeVisible();
    await expect(page.getByRole('textbox')).toHaveCount(0);

    // Ensure zero raw internal technical tokens on main consumer result
    const mainText = await page.locator('main').innerText();
    expect(mainText).not.toContain('refund_lure');
    expect(mainText).not.toContain('advance_fee');
    expect(mainText).not.toContain('sender_real_identity');
    expect(mainText).not.toMatch(/\d+\s*%/);

    // 4. Open Demo menu & switch to Analyst Workspace via "Không gian chuyên viên (Demo)"
    await page.getByRole('button', { name: /Mở menu chế độ Demo/i }).click();
    await expect(page.getByRole('button', { name: 'Không gian chuyên viên (Demo)' })).toBeVisible();
    await page.waitForTimeout(350);
    await page.screenshot({ path: path.join(SHOT_DIR, '09-demo-role-menu.png') });

    await page.getByRole('button', { name: 'Không gian chuyên viên (Demo)' }).click();
    await expect(page).toHaveURL(/\/investigation$/);
    await expect(page.getByRole('heading', { name: /Không gian điều tra/i })).toBeVisible();
    await page.screenshot({ path: path.join(SHOT_DIR, '10-analyst-workspace-desktop.png') });

    // Create & approve Pattern Card in Analyst Workspace
    await page.getByRole('checkbox').first().check();
    await page.getByRole('button', { name: /Tạo Pattern Card nháp/ }).click();
    await expect(page).toHaveURL(/\/patterns/);
    await page.getByLabel(/Tôi xác nhận đã đối chiếu các báo cáo nguồn/).check();
    await page
      .getByPlaceholder(/Nhập lý do phê duyệt/)
      .fill('Phê duyệt Pattern Card kiểm chứng M2.1 UX Protect.');
    await page.getByRole('button', { name: /Phê duyệt & Phát hành v1/ }).click();
    await expect(page.getByText(/Đã phê duyệt & tạo vector truy xuất RAG/)).toBeVisible({
      timeout: 15_000,
    });

    // 5. Return to Protect as Reporter -> unseen refund variant shows "Thủ đoạn tương tự"
    await page.getByRole('button', { name: 'Người báo cáo' }).click();
    await expect(page).toHaveURL(/\/report$/);
    await page.getByRole('link', { name: 'Kiểm tra trước giao dịch' }).click();
    await expect(page).toHaveURL(/\/protect$/);

    await page
      .getByRole('textbox')
      .fill(
        '[DỮ LIỆU GIẢ LẬP] Tin nhắn mạo danh sàn thương mại báo hoàn tiền đơn hàng lỗi, buộc chuyển phí kích hoạt vào DEMO_ACCOUNT_VARIANT_88 qua refund-portal-01.invalid.'
      );
    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();

    await expect(page.getByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeVisible({
      timeout: 20_000,
    });
    await expect(page.getByRole('heading', { name: 'Thủ đoạn tương tự' })).toBeVisible();

    await page.evaluate(() => window.scrollTo(0, 0));
    await page.screenshot({ path: path.join(SHOT_DIR, '03-suspicious-desktop-viewport.png') });
    await page.screenshot({
      path: path.join(SHOT_DIR, '03-suspicious-desktop-full.png'),
      fullPage: true,
    });

    // Expand details accordion verifies PAT-001 provenance lives inside progressive disclosure
    await page.getByRole('button', { name: /Xem chi tiết phân tích/i }).click();
    await expect(page.getByText(/PAT-001 · v1/)).toBeVisible();

    // 6. Test Editing existing message clears old result immediately & test insufficient_information
    await page.getByRole('button', { name: 'Chỉnh sửa tin nhắn này' }).click();
    await expect(page.getByRole('heading', { name: 'Khoan chuyển tiền!' })).toHaveCount(0);
    await page
      .getByRole('textbox')
      .fill('[DỮ LIỆU GIẢ LẬP] Chào bạn, vui lòng xác nhận giao dịch giúp mình nhé.');
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();
    await expect(page.getByRole('heading', { name: 'Cần kiểm tra thêm' })).toBeVisible({
      timeout: 20_000,
    });
    await page.evaluate(() => window.scrollTo(0, 0));
    await page.screenshot({ path: path.join(SHOT_DIR, '05-insufficient-info-desktop.png') });

    // 7. Test Bank notice -> no_clear_indicators with mandatory disclaimer
    await page.getByRole('button', { name: 'Kiểm tra nội dung khác' }).click();
    await page.getByRole('button', { name: 'Thông báo từ ngân hàng' }).click();
    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();
    await expect(page.getByRole('heading', { name: 'Chưa thấy dấu hiệu rõ ràng' })).toBeVisible({
      timeout: 20_000,
    });
    await expect(page.getByText(/Kết quả này không đảm bảo giao dịch an toàn\./i)).toBeVisible();
    await page.evaluate(() => window.scrollTo(0, 0));
    await page.screenshot({ path: path.join(SHOT_DIR, '06-no-clear-indicators-desktop.png') });

    // 8. Test Mock AI simulated 503 failure -> "Chưa thể kiểm tra"
    await page.getByRole('button', { name: 'Kiểm tra nội dung khác' }).click();
    await page
      .getByRole('textbox')
      .fill('[DỮ LIỆU GIẢ LẬP] [TEST_SIMULATE_AI_TIMEOUT] Kiểm tra trạng thái gián đoạn dịch vụ.');
    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();
    await expect(page.getByRole('heading', { name: 'Chưa thể kiểm tra' })).toBeVisible({
      timeout: 20_000,
    });
    await page.evaluate(() => window.scrollTo(0, 0));
    await page.screenshot({ path: path.join(SHOT_DIR, '07-provider-failure-desktop.png') });

    // 9. History drawer opens cleanly and loads historical entry
    await page.getByRole('button', { name: /Lịch sử kiểm tra/i }).click();
    await expect(page.getByRole('heading', { name: 'Lịch sử kiểm tra' })).toBeVisible();
    await page.waitForTimeout(350);
    await page.screenshot({ path: path.join(SHOT_DIR, '08-history-drawer-desktop.png') });
    await page.getByText(/Chuyển phí xác minh|hoàn tiền/i).first().click();
    await expect(page.getByText(/Đang xem lại kết quả từ lịch sử kiểm tra/i)).toBeVisible({
      timeout: 15_000,
    });

    // 10. Workspace Reset via Demo menu clears history & resets to clean State A
    await page.getByRole('button', { name: /Mở menu chế độ Demo/i }).click();
    await page.getByRole('button', { name: 'Đặt lại phiên Demo mới' }).click();
    await expect(page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' })).toBeVisible({
      timeout: 15_000,
    });
    await expect(page.getByRole('checkbox')).not.toBeChecked();
  });

  test('Mobile 390x844 layout & responsive sweep across 6 viewports (320px..1440px)', async ({
    page,
  }) => {
    fs.mkdirSync(SHOT_DIR, { recursive: true });
    await page.setViewportSize({ width: 390, height: 844 });

    await page.goto('/protect');
    await expect(page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' })).toBeVisible();

    // Verify compact header height on mobile (<= 68px) and zero overlap
    const headerBox = await page.locator('header').boundingBox();
    expect(headerBox).not.toBeNull();
    expect(headerBox!.height).toBeLessThanOrEqual(68);
    expect(headerBox!.height).toBeGreaterThanOrEqual(52);

    await assertNoHorizontalOverflow(page);
    await page.screenshot({ path: path.join(SHOT_DIR, '02-home-mobile-390-viewport.png') });
    await page.screenshot({
      path: path.join(SHOT_DIR, '02-home-mobile-390-full.png'),
      fullPage: true,
    });

    // Submit suspicious scenario on mobile 390x844
    await page.getByRole('button', { name: 'Yêu cầu nộp phí hoàn tiền' }).click();
    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();
    await expect(page.getByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeVisible({
      timeout: 20_000,
    });

    await page.evaluate(() => window.scrollTo(0, 0));
    await assertNoHorizontalOverflow(page);
    await page.screenshot({ path: path.join(SHOT_DIR, '04-suspicious-mobile-390-viewport.png') });
    await page.screenshot({
      path: path.join(SHOT_DIR, '04-suspicious-mobile-390-full.png'),
      fullPage: true,
    });

    // Keyboard navigation sanity check
    await page.keyboard.press('Tab');
    const activeTag = await page.evaluate(() => document.activeElement?.tagName ?? '');
    expect(activeTag.length).toBeGreaterThan(0);

    // Check remaining required viewports on active result state (including header non-overlap on 320px!)
    for (const vp of [
      { width: 320, height: 568 },
      { width: 360, height: 800 },
      { width: 768, height: 1024 },
      { width: 1024, height: 768 },
      { width: 1440, height: 900 },
    ]) {
      await page.setViewportSize(vp);
      await assertNoHorizontalOverflow(page);
      const brandBox = await page.locator('header a').boundingBox();
      const histBox = await page.getByRole('button', { name: /Lịch sử kiểm tra/i }).boundingBox();
      expect(brandBox).not.toBeNull();
      expect(histBox).not.toBeNull();
      expect(brandBox!.x + brandBox!.width).toBeLessThanOrEqual(histBox!.x + 1);
    }
  });

  test('M3 Analyst Discovery flow: empty /discovery -> scan 3 task-scam reports + benign control -> create draft -> approve -> Protect RAG match', async ({
    page,
  }) => {
    const DISC_SHOT_DIR = path.resolve(process.cwd(), '../../docs/screenshots/v5-discovery');
    fs.mkdirSync(DISC_SHOT_DIR, { recursive: true });

    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto('/protect');
    await expect(page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' })).toBeVisible();

    // Switch to Analyst workspace via Demo menu
    await page.getByRole('button', { name: /Mở menu chế độ Demo/i }).click();
    await page.getByRole('button', { name: 'Không gian chuyên viên (Demo)' }).click();
    await expect(page).toHaveURL(/\/investigation$/);

    // Navigate to /discovery empty state
    await page.getByRole('link', { name: 'Khám phá thủ đoạn mới' }).click();
    await expect(page).toHaveURL(/\/discovery$/);
    await expect(page.getByRole('heading', { name: 'Khám phá thủ đoạn mới' })).toBeVisible();
    await expect(page.getByText(/Chưa có đề xuất khám phá nào/)).toBeVisible();

    // Submit & analyze 3 task/commission synthetic scam reports + 1 benign notification on /report
    await page.getByRole('link', { name: 'Tiếp nhận báo cáo' }).click();
    await expect(page).toHaveURL(/\/report$/);

    const reports = [
      '[DỮ LIỆU GIẢ LẬP] Tuyển cộng tác viên làm nhiệm vụ chốt đơn ảo nhận hoa hồng 15%, yêu cầu nộp phí kích hoạt vào tài khoản DEMO_ACC_E2E_01.',
      '[DỮ LIỆU GIẢ LẬP] Nhóm làm nhiệm vụ cộng tác viên nhận hoa hồng cao, bắt chuyển khoản phí kích hoạt tới DEMO_ACC_E2E_02.',
      '[DỮ LIỆU GIẢ LẬP] Việc làm nhiệm vụ chốt đơn ảo hưởng hoa hồng theo cấp, phải chuyển khoản phí xác minh qua DEMO_ACC_E2E_03 mới rút tiền.',
      '[DỮ LIỆU GIẢ LẬP] Thông báo từ ứng dụng chính thức: sao kê giao dịch hàng tháng đã được cập nhật, không yêu cầu chuyển phí hay gửi mã OTP.',
    ];

    for (let i = 0; i < reports.length; i++) {
      const msg = reports[i];
      await page.getByRole('textbox').fill(msg);
      await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).click();
      await expect(page.getByText(`Lịch sử báo cáo trong phiên (${i + 1})`)).toBeVisible({
        timeout: 15_000,
      });
      await expect(page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' })).toBeVisible({
        timeout: 15_000,
      });
    }

    // Return to /discovery & Scan
    await page.getByRole('link', { name: 'Khám phá thủ đoạn mới' }).click();
    await expect(page).toHaveURL(/\/discovery$/);
    await page.getByRole('button', { name: 'Quét báo cáo' }).click();

    await expect(page.getByText(/Đề xuất mới: 1/)).toBeVisible({ timeout: 15_000 });
    await expect(page.getByText('Báo cáo đại diện')).toBeVisible();

    // Verify no % probability formatting on Discovery view
    const discoveryMain = await page.locator('main').innerText();
    expect(discoveryMain).not.toMatch(/0\.\d+\s*%/);

    // Create draft from discovered candidate -> navigates to /patterns?selected=...
    await page
      .getByPlaceholder(/Cụm 3 báo cáo cùng mô thức/)
      .fill('Xác nhận cụm CTV nhiệm vụ đòi phí kích hoạt từ Discovery E2E.');
    await page
      .getByLabel(/Tôi đã đối chiếu bằng chứng trích dẫn nguồn/)
      .check();
    await page.getByRole('button', { name: 'Rà soát và tạo bản nháp' }).click();

    await expect(page).toHaveURL(/\/patterns\?selected=/, { timeout: 15_000 });
    await page.getByLabel(/Tôi xác nhận đã đối chiếu các báo cáo nguồn/).check();
    await page
      .getByPlaceholder(/Nhập lý do phê duyệt/)
      .fill('Phê duyệt Pattern Card được phát hiện từ M3 Discovery.');
    await page.getByRole('button', { name: /Phê duyệt & Phát hành v1/ }).click();
    await expect(page.getByText(/Đã phê duyệt & tạo vector truy xuất RAG/)).toBeVisible({
      timeout: 15_000,
    });

    // Switch back to Reporter & verify Protect matches unseen commission variant
    await page.getByRole('button', { name: 'Người báo cáo' }).click();
    await expect(page).toHaveURL(/\/report$/);
    await page.getByRole('link', { name: 'Kiểm tra trước giao dịch' }).click();
    await expect(page).toHaveURL(/\/protect$/);

    await page
      .getByRole('textbox')
      .fill(
        '[DỮ LIỆU GIẢ LẬP] Tuyển cộng tác viên làm nhiệm vụ chuyển khoản nhận hoa hồng 20%, yêu cầu đóng phí kích hoạt tài khoản.'
      );
    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();
    await expect(page.getByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeVisible({
      timeout: 20_000,
    });
    await expect(page.getByRole('heading', { name: 'Thủ đoạn tương tự' })).toBeVisible();
  });

  test('M4 Fraud Intelligence Workspace: empty /workspace -> populated KPIs/briefing/trend -> queue link filter -> mobile Analyst drawer', async ({
    page,
  }) => {
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto('/protect');

    // Switch to Analyst via Demo menu -> open /workspace empty state via sidebar link "Tổng quan"
    await page.getByRole('button', { name: /Mở menu chế độ Demo/i }).click();
    await page.getByRole('button', { name: 'Không gian chuyên viên (Demo)' }).click();
    await expect(page).toHaveURL(/\/investigation$/);

    await page.getByRole('link', { name: 'Tổng quan' }).click();
    await expect(page).toHaveURL(/\/workspace$/);
    await expect(page.getByRole('heading', { name: 'Tổng quan chống gian lận' })).toBeVisible();
    await expect(page.getByText(/Workspace hiện chưa có dữ liệu báo cáo giả lập/)).toBeVisible();

    // Submit & analyze 3 cohesive commission scam reports -> run Discovery scan
    await page.getByRole('link', { name: 'Tiếp nhận báo cáo' }).click();
    const msgs = [
      '[DỮ LIỆU GIẢ LẬP] Tuyển cộng tác viên làm nhiệm vụ chốt đơn ảo nhận hoa hồng 15%, yêu cầu nộp phí kích hoạt vào tài khoản DEMO_WS_E2E_01.',
      '[DỮ LIỆU GIẢ LẬP] Nhóm làm nhiệm vụ cộng tác viên nhận hoa hồng cao, bắt chuyển khoản phí kích hoạt tới DEMO_WS_E2E_02.',
      '[DỮ LIỆU GIẢ LẬP] Việc làm nhiệm vụ chốt đơn ảo hưởng hoa hồng theo cấp, phải chuyển khoản phí xác minh qua DEMO_WS_E2E_03 mới rút tiền.',
    ];
    for (let i = 0; i < msgs.length; i++) {
      await page.getByRole('textbox').fill(msgs[i]);
      await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).click();
      await expect(page.getByText(`Lịch sử báo cáo trong phiên (${i + 1})`)).toBeVisible({ timeout: 15_000 });
      await expect(page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' })).toBeVisible({ timeout: 15_000 });
    }

    await page.getByRole('link', { name: 'Khám phá thủ đoạn mới' }).click();
    await page.getByRole('button', { name: 'Quét báo cáo' }).click();
    await expect(page.getByText(/Đề xuất mới: 1/)).toBeVisible({ timeout: 15_000 });

    // Return to /workspace -> verify populated metrics, briefing, chart & table fallback
    await page.getByRole('link', { name: 'Tổng quan' }).click();
    await expect(page).toHaveURL(/\/workspace$/);
    await expect(page.getByText('Có 1 nhóm hành vi mới cần rà soát.')).toBeVisible({ timeout: 15_000 });
    await expect(page.getByRole('img', { name: /Biểu đồ xu hướng báo cáo trong 7 ngày/i })).toBeVisible();

    await page.getByRole('button', { name: 'Xem bảng số liệu' }).click();
    await expect(page.getByRole('table', { name: /Bảng xu hướng báo cáo theo ngày UTC/i })).toBeVisible();

    // Navigate from Task Queue link into filtered Discovery view
    await page.getByRole('link', { name: /Rà soát nhóm hành vi/i }).click();
    await expect(page).toHaveURL(/\/discovery\?status=pending_review$/);

    // Mobile 390x844 Analyst Drawer check with zero horizontal overflow
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto('/workspace');
    await expect(page.getByRole('heading', { name: 'Tổng quan chống gian lận' })).toBeVisible();
    await assertNoHorizontalOverflow(page);
    await page.getByRole('button', { name: 'Mở menu điều hướng' }).click();
    await expect(page.getByRole('link', { name: 'Kho tri thức' })).toBeVisible();
  });

  test('Guided Demo V5: /protect entry -> 15-report sample -> /discovery novel eSIM -> approve PAT-002 -> Step 7 RAG match + mobile 390x844', async ({
    page,
  }) => {
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto('/protect');
    await expect(page.getByRole('heading', { name: 'An tâm trước mỗi giao dịch.' })).toBeVisible();

    // Load 15-report guided sample case directly from 2-option Protect banner
    await page.getByRole('button', { name: /Khám phá vụ việc mẫu/i }).click();
    await expect(page).toHaveURL(/\/workspace$/, { timeout: 15_000 });
    await expect(page.getByTestId('guided-journey-bar')).toBeVisible();
    await expect(page.getByText(/Trong 7 ngày qua · 15 đã phân tích/)).toBeVisible({ timeout: 15_000 });

    // Scan Discovery and surface novel eSIM candidate despite active PAT-001
    await page.getByRole('link', { name: 'Khám phá thủ đoạn mới' }).click();
    await expect(page).toHaveURL(/\/discovery$/);
    await page.getByRole('button', { name: 'Quét báo cáo' }).click();
    await expect(page.getByText(/Đề xuất mới:/)).toBeVisible({ timeout: 15_000 });

    const esimItem = page.locator('li, [role="button"], button').filter({ hasText: /eSIM/i }).first();
    if (await esimItem.isVisible().catch(() => false)) {
      await esimItem.click();
    }

    await page
      .getByPlaceholder(/Cụm 3 báo cáo cùng mô thức/)
      .fill('Xác nhận cụm eSIM 5G phát hiện từ bộ dữ liệu mẫu Guided Demo V5.');
    await page.getByLabel(/Tôi đã đối chiếu bằng chứng trích dẫn nguồn/).check();
    await page.getByRole('button', { name: 'Rà soát và tạo bản nháp' }).click();

    await expect(page).toHaveURL(/\/patterns\?selected=/, { timeout: 15_000 });
    await page.getByLabel(/Tôi xác nhận đã đối chiếu các báo cáo nguồn/).check();
    await page
      .getByPlaceholder(/Nhập lý do phê duyệt/)
      .fill('Phê duyệt thẻ Pattern Card mới phát hiện từ Guided Demo.');
    await page.getByRole('button', { name: /Phê duyệt & Phát hành v1/ }).click();
    await expect(page.getByText(/Đã phê duyệt & tạo vector truy xuất RAG/)).toBeVisible({ timeout: 15_000 });

    // Trigger Step 7 Guided Journey pre-fill (does NOT auto-submit) -> consent -> analyze unseen variant
    await page.getByRole('listitem').filter({ hasText: /7\. Thử biến thể mới trên Protect/ }).click();
    await expect(page).toHaveURL(/\/protect/, { timeout: 15_000 });
    await expect(page.getByRole('textbox')).toHaveValue(/eSIM/i);

    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: 'Kiểm tra với AI' }).click();
    await expect(page.getByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeVisible({ timeout: 20_000 });
    await expect(page.getByRole('heading', { name: 'Thủ đoạn tương tự' })).toBeVisible();

    // Mobile 390x844 overflow check with Guided Journey bar present
    await page.setViewportSize({ width: 390, height: 844 });
    await assertNoHorizontalOverflow(page);
    await page.goto('/workspace');
    await expect(page.getByRole('heading', { name: 'Tổng quan chống gian lận' })).toBeVisible();
    await assertNoHorizontalOverflow(page);
  });

  test('Unified Multimodal AI Input V5: empty composer -> attach image -> AI processing state -> single-submit Protect result from image + Text+Image + Mobile 390x844', async ({
    page,
  }) => {
    const UNIFIED_SHOT_DIR = path.resolve(process.cwd(), '../../docs/screenshots/v5-unified');
    fs.mkdirSync(UNIFIED_SHOT_DIR, { recursive: true });
    const fixturePng = path.resolve(process.cwd(), '../../tests/fixtures/synthetic_chat_scam.png');

    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto('/protect');

    // Verify zero tabs, zero OCR extraction button, unified placeholder present
    await expect(page.getByRole('tab')).toHaveCount(0);
    await expect(page.getByRole('button', { name: /Trích xuất văn bản/i })).toHaveCount(0);
    await expect(page.getByText(/15 báo cáo/i)).toHaveCount(0);
    await expect(
      page.getByPlaceholder('Dán tin nhắn, mô tả tình huống hoặc gửi ảnh chụp màn hình...')
    ).toBeVisible();
    await expect(page.getByTestId('composer-attach-button')).toBeVisible();
    await assertNoHorizontalOverflow(page);

    // Screenshot 1: Unified composer without image
    await page.screenshot({
      path: path.join(UNIFIED_SHOT_DIR, '01-unified-composer-empty.png'),
      fullPage: true,
    });

    // Attach PNG image -> inline thumbnail preview inside composer (NO provider call yet!)
    await page.getByTestId('protect-image-file-input').setInputFiles(fixturePng);
    await expect(page.getByTestId('composer-image-preview')).toBeVisible();
    await expect(page.getByTestId('extracted-text-review')).toHaveCount(0);

    // Screenshot 2: Unified composer with attached image
    await page.screenshot({
      path: path.join(UNIFIED_SHOT_DIR, '02-unified-composer-with-image.png'),
      fullPage: true,
    });

    // Capture Mobile 390x844 screenshot of unified composer with image + verify zero overflow
    await page.setViewportSize({ width: 390, height: 844 });
    await assertNoHorizontalOverflow(page);
    await page.screenshot({
      path: path.join(UNIFIED_SHOT_DIR, '05-mobile-layout.png'),
      fullPage: true,
    });

    // Return to desktop, verify ZERO legacy /inputs/image/extract calls and add gentle route delay on /protect/submit to deterministically capture Screenshot 3
    await page.setViewportSize({ width: 1440, height: 900 });
    let legacyOcrCalls = 0;
    await page.route('**/api/v1/inputs/image/extract', async (route) => {
      legacyOcrCalls += 1;
      await route.continue();
    });
    await page.route('**/api/v1/protect/submit', async (route) => {
      await new Promise((r) => setTimeout(r, 900));
      await route.continue();
    });

    await expect(page.getByTestId('composer-external-provider-notice')).toBeVisible();
    await page.getByRole('checkbox').check();
    await page.getByTestId('composer-submit-button').click();

    await expect(page.getByTestId('protect-analyzing-view')).toBeVisible({ timeout: 5_000 });
    await expect(page.getByText(/ScamGraph đang kiểm tra nội dung của bạn\.\.\./i)).toBeVisible();
    await expect(page.getByTestId('protect-analyzing-stage')).toContainText(/phân tích hình ảnh/i);

    // Screenshot 3: Unified AI processing state
    await page.screenshot({
      path: path.join(UNIFIED_SHOT_DIR, '03-ai-processing-state.png'),
      fullPage: true,
    });

    // Single-submit native multimodal flows straight into standard Protect result (NO intermediate OCR screen!)
    await expect(page.getByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeVisible({
      timeout: 20_000,
    });
    await expect(page.getByTestId('extracted-text-review')).toHaveCount(0);
    await expect(page.getByTestId('image-evidence-provenance-note')).toBeVisible();
    await expect(page.getByTestId('visual-observations-box')).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Bạn nên làm gì ngay?' })).toBeVisible();
    expect(legacyOcrCalls).toBe(0);

    // Screenshot 4: Protect result from image
    await page.evaluate(() => window.scrollTo(0, 0));
    await page.screenshot({
      path: path.join(UNIFIED_SHOT_DIR, '04-protect-result-from-image.png'),
      fullPage: true,
    });

    // Verify Text + Image combined single-submit works cleanly too (0 legacy OCR calls!)
    await page.unroute('**/api/v1/protect/submit');
    await page.getByRole('button', { name: 'Kiểm tra nội dung khác' }).click();
    await expect(page.getByTestId('composer-image-preview')).toHaveCount(0);
    await page
      .getByRole('textbox')
      .fill('Tin nhắn trong ảnh này có phải lừa đảo hoàn tiền không?');
    await page.getByTestId('protect-image-file-input').setInputFiles(fixturePng);
    await expect(page.getByTestId('composer-image-preview')).toBeVisible();
    await page.getByRole('checkbox').check();
    await page.getByTestId('composer-submit-button').click();
    await expect(page.getByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeVisible({
      timeout: 20_000,
    });
    expect(legacyOcrCalls).toBe(0);
    await page.unroute('**/api/v1/inputs/image/extract');

    // Verify mobile layout on result state has zero overflow
    await page.setViewportSize({ width: 390, height: 844 });
    await assertNoHorizontalOverflow(page);
  });
});
