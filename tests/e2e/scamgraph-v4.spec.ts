import { expect, test } from '../../src/scamgraph-web/node_modules/@playwright/test';

test('T22 ScamGraph V4 end-to-end loop: intake -> investigation -> approve pattern -> RAG warning -> hard negative -> reset + mobile & session expiry UX', async ({
  page,
  context,
}) => {
  await page.goto('/report');

  // 1. Submit initial synthetic report (no approved Pattern Card yet -> no_match)
  await page.getByText('1. Kịch bản hoàn tiền #1').click();
  await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).click();
  await expect(page.getByText('Đối chiếu: Chưa có Pattern Card khớp')).toBeVisible();

  // 2. Switch to Analyst role & inspect Investigation Workspace
  await page.getByRole('button', { name: 'Chuyên viên' }).click();
  await page.getByRole('link', { name: 'Không gian điều tra' }).click();

  // Select analyzed report checkbox & generate Draft Pattern Card
  const checkbox = page.getByRole('checkbox').first();
  await checkbox.check();
  await page.getByRole('button', { name: /Tạo Pattern Card nháp/ }).click();

  // 3. Approve Draft Pattern Card on /patterns
  await expect(page).toHaveURL(/\/patterns/);
  await expect(page.getByText(/Bản nháp · Chưa đưa vào RAG/).first()).toBeVisible();

  await page.getByLabel(/Tôi xác nhận đã đối chiếu các báo cáo nguồn/).check();
  await page
    .getByPlaceholder(/Nhập lý do phê duyệt/)
    .fill('Đã kiểm chứng báo cáo nguồn và điều kiện loại trừ qua E2E test.');
  await page.getByRole('button', { name: /Phê duyệt & Phát hành v1/ }).click();
  await expect(page.getByText(/Đã phê duyệt & tạo vector truy xuất RAG/)).toBeVisible();

  // 4. Switch back to Reporter & submit unseen refund variant -> retrieves approved PAT-001 v1!
  await page.getByRole('button', { name: 'Người báo cáo' }).click();
  await page.getByText('3. Biến thể hoàn tiền mới').click();
  await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).click();
  await expect(page.getByText('Đối chiếu: Có Pattern Card đã duyệt')).toBeVisible();
  await expect(page.getByText(/PAT-001 · v1/)).toBeVisible();

  // 5. Submit legitimate / hard-negative notice -> respects exclusions, never claims absolute safety
  await page.getByText('4. Thông báo hợp lệ / Hard Negative').click();
  await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).click();
  await expect(page.getByText(/Chưa rõ dấu hiệu lừa đảo/).first()).toBeVisible();

  // 6. Switch to Analyst & Reset Workspace -> Gen increments to Gen 2
  await page.getByRole('button', { name: 'Chuyên viên' }).click();
  await page.getByRole('button', { name: 'Đặt lại' }).click();
  await page.getByRole('button', { name: 'Xác nhận đặt lại' }).click();
  await expect(page.getByText(/Gen 2/)).toBeVisible();

  // 7. FIX-08: Verify mobile viewport (375x812) has no horizontal overflow and key controls stay accessible
  await page.setViewportSize({ width: 375, height: 812 });
  await page.goto('/report');
  const hasOverflow = await page.evaluate(
    () => document.documentElement.scrollWidth > document.documentElement.clientWidth + 2
  );
  expect(hasOverflow).toBe(false);

  // 8. FIX-08: Simulate expired session cookie -> triggers automatic workspace session recovery
  await context.clearCookies();
  await page.getByText('1. Kịch bản hoàn tiền #1').click();
  await page.getByRole('button', { name: 'Gửi & Phân tích báo cáo' }).click();
  await expect(page.getByText(/Gen 1/)).toBeVisible();
});
