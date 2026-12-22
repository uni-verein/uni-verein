import { test, expect } from '@playwright/test';
import { APP_BASE, BackendClient } from './BackendClient';
import { Role } from '../src/types';

const backend = new BackendClient();
const createdUserIds = new Set<string>();
let createdWebPageSettings = false;
const NEW_PASSWORD = 'Reset-Password-9!x';

test.beforeAll(async () => {
  await backend.init();
});

test.afterAll(async () => {
  for (const id of createdUserIds) {
    await backend.deleteUser(id);
  }
  await backend.deleteMailSettings();
  if (createdWebPageSettings) {
    await backend.deleteWebPageSettings();
  }
});

test.describe('Password reset by mail', () => {
  test.describe.configure({ mode: 'serial' });

  test('The login page offers no reset link without mail settings', async ({ page }) => {
    await backend.deleteMailSettings();

    await page.goto(APP_BASE);

    await expect(page.getByRole('button', { name: 'Anmelden' })).toBeVisible();
    await expect(page.getByRole('link', { name: 'Passwort vergessen?' })).toHaveCount(0);
  });

  test('A user resets the password end to end', async ({ page, browser }) => {
    createdWebPageSettings =
      (await backend.ensureWebPageSettings('Test web page')) || createdWebPageSettings;
    await backend.updateMailSettings();
    await backend.deleteAllPapercutMessages();
    const email = `reset_${Date.now()}@test.example`;
    const user = await backend.createUser(Role.USER, email);
    createdUserIds.add(user.id);

    await page.goto(APP_BASE);
    await page.getByRole('link', { name: 'Passwort vergessen?' }).click();
    await expect(page.getByRole('heading', { name: 'Passwort vergessen' })).toBeVisible();
    await page.getByRole('textbox', { name: 'Benutzername oder E-Mail-Adresse' }).fill(email);
    await page.getByRole('button', { name: 'Link senden' }).click();
    await expect(page.getByText('Wenn ein Konto mit diesen Angaben existiert')).toBeVisible();

    const link = await backend.waitForMailLink(email);
    const resetContext = await browser.newContext();
    const resetPage = await resetContext.newPage();
    await resetPage.goto(`${APP_BASE}${link}`);
    await expect(
      resetPage.getByRole('heading', { name: 'Neues Passwort festlegen' }),
    ).toBeVisible();

    await resetPage.locator('form input').nth(0).fill('zu-kurz');
    await resetPage.locator('form input').nth(1).fill('zu-kurz');
    await resetPage.getByRole('button', { name: 'Passwort speichern' }).click();
    await expect(resetPage.getByText('Passwort muss mindestens 12 Zeichen')).toBeVisible();

    await resetPage.locator('form input').nth(0).fill(NEW_PASSWORD);
    await resetPage.locator('form input').nth(1).fill(NEW_PASSWORD);
    await resetPage.getByRole('button', { name: 'Passwort speichern' }).click();
    await expect(resetPage.getByText('Dein Passwort wurde geändert')).toBeVisible();

    await resetPage.goto(`${APP_BASE}${link}`);
    await resetPage.locator('form input').nth(0).fill('Another-Password-1!');
    await resetPage.locator('form input').nth(1).fill('Another-Password-1!');
    await resetPage.getByRole('button', { name: 'Passwort speichern' }).click();
    await expect(resetPage.getByText('Dieser Link ist ungültig')).toBeVisible();
    await resetContext.close();

    const token = await backend.loginUser(user.username, NEW_PASSWORD);
    expect(token).toBeTruthy();
  });

  test('An unknown account gets the same neutral answer and no mail', async ({ page }) => {
    await backend.deleteAllPapercutMessages();

    await page.goto(`${APP_BASE}/forgot-password`);
    await page
      .getByRole('textbox', { name: 'Benutzername oder E-Mail-Adresse' })
      .fill(`nobody_${Date.now()}@test.example`);
    await page.getByRole('button', { name: 'Link senden' }).click();

    await expect(page.getByText('Wenn ein Konto mit diesen Angaben existiert')).toBeVisible();
    await new Promise((resolve) => setTimeout(resolve, 1500));
    expect(await backend.getPapercutMessageCount()).toBe(0);
  });

  test('An invalid link is reported', async ({ page }) => {
    await page.goto(`${APP_BASE}/reset-password?user=${crypto.randomUUID()}&token=invalid`);
    await page.locator('form input').nth(0).fill(NEW_PASSWORD);
    await page.locator('form input').nth(1).fill(NEW_PASSWORD);
    await page.getByRole('button', { name: 'Passwort speichern' }).click();

    await expect(page.getByText('Dieser Link ist ungültig')).toBeVisible();
  });
});
