import { test as setup } from '@playwright/test';
import { STORAGE_STATE } from '../playwright.config';
import { login } from '../helpers/umbraco';

setup('log in as admin through the backoffice login form', async ({ page }) => {
  await login(page);
  await page.context().storageState({ path: STORAGE_STATE });
});
