import { expect, test } from '../../src/scamgraph-web/node_modules/@playwright/test';

test.describe('ScamGraph V5 — M2 ScamGraph Protect E2E', () => {
  test('Default /protect route, pre-transfer check, Analyst Pattern Card loop, hard negative & workspace reset', async ({
    page,
  }) => {
    // 1. Default root route redirects cleanly to /protect for Reporter
    await page.goto('/');
    await expect(page).toHaveURL(/\/protect$/);
    await expect(page.getByText(/Gen 1/)).toBeVisible();
    await expect(page.getByRole('heading', { name: /Kiểm tra dấu hiệu lừa đảo/i })).toBeVisible();

    // Reporter nav hides Analyst-only routes
    await expect(page.getByRole('link', { name: 'Không gian điều tra' })).toHaveCount(0);
    await expect(page.getByRole('link', { name: 'Tri thức Pattern Card' })).toHaveCount(0);

    // 2. Unchecked consent checkbox blocks submission client-side
    await page.getByRole('button', { name: 'Giả mạo hoàn tiền đơn hàng' }).click();
    await page.getByRole('button', { name: /Kiểm tra trước khi chuyển tiền/i }).click();
    await expect(page.getByRole('alert')).toContainText(/xác nhận/i);

    // 3. Check consent and run suspicious scenario
    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: /Kiểm tra trước khi chuyển tiền/i }).click();

    const resultRegion = page.getByRole('region', { name: 'Kết quả kiểm tra rủi ro' });
    await expect(
      resultRegion.getByText(/Cảnh báo: Có dấu hiệu rủi ro lừa đảo cao/i)
    ).toBeVisible({ timeout: 20_000 });
    await expect(page.getByText(/Dấu hiệu trích xuất từ nội dung bạn gửi/i)).toBeVisible();
    await expect(page.getByText(/Khuyến nghị hành động trước khi chuyển tiền/i)).toBeVisible();

    // Protect result must never expose uncalibrated % risk score or raw similarity float
    const resultText = await resultRegion.innerText();
    expect(resultText).not.toMatch(/\d+\s*%/);

    await page.screenshot({
      path: '../../docs/screenshots/v5-protect-suspicious-desktop.png',
      fullPage: true,
    });

    // 4. Analyst creates and approves a Pattern Card so Protect KnowledgeMatch cites it
    await page.getByRole('button', { name: 'Chuyên viên' }).click();
    await expect(page.getByRole('link', { name: 'Không gian điều tra' })).toBeVisible();
    await page.getByRole('link', { name: 'Không gian điều tra' }).click();
    await expect(page).toHaveURL(/\/investigation$/);

    await page.getByRole('checkbox').first().check();
    await page.getByRole('button', { name: /Tạo Pattern Card nháp/ }).click();

    await expect(page).toHaveURL(/\/patterns/);
    await page.getByLabel(/Tôi xác nhận đã đối chiếu các báo cáo nguồn/).check();
    await page
      .getByPlaceholder(/Nhập lý do phê duyệt/)
      .fill('Phê duyệt Pattern Card qua E2E ScamGraph V5 Protect.');
    await page.getByRole('button', { name: /Phê duyệt & Phát hành v1/ }).click();
    await expect(page.getByText(/Đã phê duyệt & tạo vector truy xuất RAG/)).toBeVisible({
      timeout: 15_000,
    });

    // 5. Switch back to Reporter and check unseen refund variant on /protect -> matched approved Pattern Card
    await page.getByRole('button', { name: 'Người báo cáo' }).click();
    await expect(page).toHaveURL(/\/report$/);
    await page.getByRole('link', { name: 'Kiểm tra trước giao dịch' }).click();
    await expect(page).toHaveURL(/\/protect$/);

    await page
      .getByRole('textbox')
      .fill(
        '[DỮ LIỆU GIẢ LẬP] Tin nhắn mạo danh đơn vị vận chuyển báo hoàn tiền kiện hàng thất lạc nhưng yêu cầu thanh toán phí kích hoạt hồ sơ vào DEMO_ACCOUNT_VARIANT_88 qua refund-portal-01.invalid.'
      );
    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: /Kiểm tra trước khi chuyển tiền/i }).click();

    await expect(page.getByText(/Đối chiếu tri thức mô thức đã kiểm duyệt/i)).toBeVisible({
      timeout: 20_000,
    });
    await expect(page.getByText(/PAT-001 · v1/)).toBeVisible();

    // 6. Hard negative check must NOT promise absolute safety
    await page.getByRole('button', { name: /Thông báo đối soát chính thức/i }).click();
    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: /Kiểm tra trước khi chuyển tiền/i }).click();
    await expect(
      page.getByText(/Chưa ghi nhận dấu hiệu lừa đảo rõ ràng trong nội dung này/i)
    ).toBeVisible({ timeout: 20_000 });
    await expect(page.getByText(/KHÔNG khẳng định giao dịch an toàn tuyệt đối/i)).toBeVisible();

    // 7. Workspace reset clears Protect active result & increments generation
    await page.getByRole('button', { name: 'Chuyên viên' }).click();
    await page.getByRole('button', { name: 'Đặt lại' }).click();
    await page.getByRole('button', { name: 'Xác nhận đặt lại' }).click();
    await expect(page.getByText(/Gen 2/)).toBeVisible({ timeout: 15_000 });
    await page.getByRole('button', { name: 'Người báo cáo' }).click();
    await page.getByRole('link', { name: 'Kiểm tra trước giao dịch' }).click();
    await expect(page).toHaveURL(/\/protect$/);
    await expect(page.getByText(/KHÔNG khẳng định giao dịch an toàn tuyệt đối/i)).toHaveCount(0);
    await expect(page.getByRole('checkbox')).not.toBeChecked();
  });

  test('Mobile 390x844 layout has zero horizontal overflow and covers insufficient_info + suspicious outcomes', async ({
    page,
  }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto('/protect');
    await expect(page.getByRole('heading', { name: /Kiểm tra dấu hiệu lừa đảo/i })).toBeVisible();

    const overflow = await page.evaluate(
      () => document.documentElement.scrollWidth - document.documentElement.clientWidth
    );
    expect(overflow).toBeLessThanOrEqual(2);

    // Preset #2 without refund/fee keywords demonstrates insufficient_information fallback in mock mode
    await page.getByRole('button', { name: 'Vay tiền gấp qua tài khoản lạ' }).click();
    await page.getByRole('checkbox').check();
    await page.getByRole('button', { name: /Kiểm tra trước khi chuyển tiền/i }).click();
    await expect(
      page.getByText(/Chưa đủ dữ liệu để kết luận rõ ràng/i)
    ).toBeVisible({ timeout: 20_000 });

    // Preset #1 demonstrates suspicious warning card on mobile
    await page.getByRole('button', { name: 'Giả mạo hoàn tiền đơn hàng' }).click();
    await page.getByRole('button', { name: /Kiểm tra trước khi chuyển tiền/i }).click();
    await expect(
      page.getByText(/Cảnh báo: Có dấu hiệu rủi ro lừa đảo cao/i)
    ).toBeVisible({ timeout: 20_000 });

    const overflowAfterResult = await page.evaluate(
      () => document.documentElement.scrollWidth - document.documentElement.clientWidth
    );
    expect(overflowAfterResult).toBeLessThanOrEqual(2);

    await page.screenshot({
      path: '../../docs/screenshots/v5-protect-mobile.png',
      fullPage: true,
    });
  });
});
