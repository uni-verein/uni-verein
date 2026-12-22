import { test, expect } from '@playwright/test';
import { APP_BASE, authenticate, BackendClient } from './BackendClient';
import { Role } from '../src/types';

const backend = new BackendClient();
const createdUserIds = new Set<string>();
let createdWebPageSettings = false;
const PASSWORD = 'Invited-Password-9!x';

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

test.describe('User invitation by mail', () => {
  test.describe.configure({ mode: 'serial' });

  test('An administrator invites a user who accepts the invitation', async ({ page, browser }) => {
    createdWebPageSettings =
      (await backend.ensureWebPageSettings('Test web page')) || createdWebPageSettings;
    await backend.updateMailSettings();
    await backend.deleteAllPapercutMessages();
    const admin = await backend.createUser(Role.ADMIN);
    createdUserIds.add(admin.id);
    const token = await backend.loginUser(admin.username, admin.password);
    const username = `invited_${Date.now()}`;
    const takenName = admin.username;
    const email = `${username}@test.example`;

    await authenticate(page, token);
    await page.goto(APP_BASE);
    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await page.getByRole('button', { name: 'Nutzerverwaltung', exact: true }).click();
    await page.getByRole('button', { name: 'Neuer Nutzer' }).click();
    await page.getByLabel('Per E-Mail einladen').check();
    await expect(page.getByRole('textbox', { name: 'Username' })).toHaveCount(0);
    await expect(page.getByRole('textbox', { name: 'Passwort' })).toHaveCount(0);
    await page.getByRole('textbox', { name: 'E-Mail' }).fill(email);
    await page.getByRole('button', { name: 'Speichern' }).click();

    await expect(page.getByRole('alert').filter({ hasText: 'Einladung versendet.' })).toBeVisible();
    const row = page.getByRole('row', { name: new RegExp(email) });
    await expect(row.getByText('Eingeladen')).toBeVisible();
    await expect(row.getByLabel('Einladung erneut senden')).toBeVisible();
    await expect(row.getByLabel('Einladung widerrufen')).toBeVisible();

    const link = await backend.waitForMailLink(email);
    const inviteContext = await browser.newContext();
    const invitePage = await inviteContext.newPage();
    await invitePage.goto(`${APP_BASE}${link}`);
    await expect(invitePage.getByRole('heading', { name: 'Einladung annehmen' })).toBeVisible();
    await invitePage.locator('form input').nth(0).fill(takenName);
    await invitePage.locator('form input').nth(1).fill(PASSWORD);
    await invitePage.locator('form input').nth(2).fill(PASSWORD);
    await invitePage.getByRole('button', { name: 'Konto aktivieren' }).click();
    await expect(invitePage.getByText('Dieser Nutzername ist bereits vergeben')).toBeVisible();
    await invitePage.locator('form input').nth(0).fill(username);
    await invitePage.getByRole('button', { name: 'Konto aktivieren' }).click();
    await expect(invitePage.getByRole('button', { name: 'Abmelden' })).toBeVisible({
      timeout: 10_000,
    });
    await inviteContext.close();

    await page.reload();
    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await page.getByRole('button', { name: 'Nutzerverwaltung', exact: true }).click();
    await expect(page.getByRole('row', { name: new RegExp(username) })).toBeVisible();
    await expect(
      page.getByRole('row', { name: new RegExp(username) }).getByText('Eingeladen'),
    ).toHaveCount(0);

    const invitedToken = await backend.loginUser(username, PASSWORD);
    expect(invitedToken).toBeTruthy();
    const users = await (
      await fetch(`${APP_BASE}/api/users`, {
        headers: { Authorization: `Bearer ${token}` },
      })
    ).json();
    const invited = users.items.find((u: { username: string }) => u.username === username);
    createdUserIds.add(invited.id);
  });

  test('An administrator revokes an invitation', async ({ page }) => {
    await backend.deleteAllPapercutMessages();
    const admin = await backend.createUser(Role.ADMIN);
    createdUserIds.add(admin.id);
    const token = await backend.loginUser(admin.username, admin.password);
    const username = `revoked_${Date.now()}`;
    const email = `${username}@test.example`;

    await authenticate(page, token);
    await page.goto(APP_BASE);
    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await page.getByRole('button', { name: 'Nutzerverwaltung', exact: true }).click();
    await page.getByRole('button', { name: 'Neuer Nutzer' }).click();
    await page.getByLabel('Per E-Mail einladen').check();
    await page.getByRole('textbox', { name: 'E-Mail' }).fill(email);
    await page.getByRole('button', { name: 'Speichern' }).click();
    const link = await backend.waitForMailLink(email);

    await page
      .getByRole('row', { name: new RegExp(email) })
      .getByLabel('Einladung widerrufen')
      .click();
    await page.getByRole('button', { name: 'Widerrufen' }).click();
    await expect(
      page.getByRole('alert').filter({ hasText: 'Einladung widerrufen.' }),
    ).toBeVisible();
    await expect(page.getByRole('row', { name: new RegExp(email) })).toHaveCount(0);

    await page.context().clearCookies();
    await page.goto(`${APP_BASE}${link}`);
    await page.locator('form input').nth(0).fill(username);
    await page.locator('form input').nth(1).fill(PASSWORD);
    await page.locator('form input').nth(2).fill(PASSWORD);
    await page.getByRole('button', { name: 'Konto aktivieren' }).click();
    await expect(page.getByText('Dieser Einladungslink ist ungültig')).toBeVisible();
  });
});
