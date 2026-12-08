import { expect, type Locator, type Page } from '@playwright/test';

/** Fixed login for every dev site (sites/v17, v18, v19 appsettings.json). */
export const ADMIN = { email: 'admin@example.com', password: '1234567890' };

/** Keys from the shared uSync seed in sites/uSync. */
export const KEYS = {
  /** Home: its gridContent has a Simple rule in sites/vNN/blockfilter/home.json (only "RTE Block"). */
  homeContent: 'fdde88e4-3ef6-4b7c-a4be-72bd606af5e1',
  /** Page: same block grid data type, no rule (control case). */
  pageContent: 'e262f138-420f-4c3e-b19d-ab649bbff3ce',
  homeDocumentType: 'f88a6261-794d-4667-b4cb-2748c5043361',
};

/** Every block configured on the "Default Grid Content" data type. */
export const ALL_BLOCKS = ['Code Block', 'RTE Block', 'Secret Block', 'Secret THREE Columns', 'Two Columns'];

/** Logs in through the real backoffice login form. */
export async function login(page: Page) {
  await page.goto('/umbraco');
  await page.locator('input[name="username"]').fill(ADMIN.email);
  await page.locator('input[name="password"]').fill(ADMIN.password);
  await page.getByRole('button', { name: /login/i }).click();
  // The section bar only renders for an authenticated user.
  await expect(page.getByRole('tab', { name: 'Content' }).or(page.getByRole('link', { name: 'Content', exact: true })).first())
    .toBeVisible({ timeout: 30_000 });
}

export async function openDocument(page: Page, key: string) {
  await page.goto(`/umbraco/section/content/workspace/document/edit/${key}/invariant`);
  await expect(page.getByText('Grid Content').first()).toBeVisible({ timeout: 30_000 });
}

/**
 * Opens the block catalogue from the root-level "Add content" button of the block grid and waits for
 * Block Filter's remodel call, so assertions run against the filtered set.
 * Returns the catalogue modal element (Block Filter's replacement of the core modal).
 */
export async function openBlockCatalogue(page: Page): Promise<Locator> {
  const remodel = page.waitForResponse(
    (r) => r.url().includes('/blockfilter/remodel') && r.request().method() === 'POST',
    { timeout: 30_000 },
  );
  // Area "Add content" buttons come first; the last one adds at the root of the grid.
  await page.getByRole('link', { name: 'Add content', exact: true }).last().click();
  const response = await remodel;
  expect(response.status(), 'POST blockfilter/remodel').toBe(200);

  const modal = page.locator('umb-block-catalogue-modal-extend');
  await expect(modal, 'Block Filter replaces the core catalogue modal').toBeVisible();
  return modal;
}

/** Names of the block cards shown in the catalogue, sorted. */
export async function blockNames(modal: Locator): Promise<string[]> {
  const names = await modal
    .locator('uui-card-block-type')
    .evaluateAll((cards) => cards.map((c) => (c as HTMLElement & { name?: string }).name ?? ''));
  return names.sort();
}
