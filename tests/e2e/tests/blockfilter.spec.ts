import { expect, test } from '@playwright/test';
import { ALL_BLOCKS, KEYS, blockNames, openBlockCatalogue, openDocument } from '../helpers/umbraco';

test.describe('block catalogue filtering', () => {
  test('a property with a Simple rule only offers the allowed blocks', async ({ page }) => {
    await openDocument(page, KEYS.homeContent);
    const modal = await openBlockCatalogue(page);

    await expect(modal.locator('uui-card-block-type')).toHaveCount(1);
    expect(await blockNames(modal)).toEqual(['RTE Block']);
  });

  test('a property without a rule offers every block (control)', async ({ page }) => {
    await openDocument(page, KEYS.pageContent);
    const modal = await openBlockCatalogue(page);

    await expect(modal.locator('uui-card-block-type')).toHaveCount(ALL_BLOCKS.length);
    expect(await blockNames(modal)).toEqual([...ALL_BLOCKS].sort());
  });
});

test.describe('settings tab', () => {
  test('the BlockFilter tab on a document type shows the saved rule', async ({ page }) => {
    await page.goto(`/umbraco/section/settings/workspace/document-type/edit/${KEYS.homeDocumentType}`);

    const tab = page.getByRole('tab', { name: 'BlockFilter' });
    await expect(tab).toBeVisible({ timeout: 30_000 });
    await tab.click();

    const box = page.locator('uui-box[headline="Grid Content"]');
    await expect(box).toBeVisible();
    await expect(box.locator('uui-button', { hasText: 'Simple' })).toHaveAttribute('look', 'primary');

    const checkbox = (name: string) =>
      box.locator('label.block-check', { hasText: name }).locator('uui-checkbox');
    await expect(checkbox('RTE Block')).toHaveAttribute('checked', '');
    await expect(checkbox('Code Block')).not.toHaveAttribute('checked', '');
  });
});
