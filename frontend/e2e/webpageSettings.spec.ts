import { test, expect, Page } from '@playwright/test';
import { authenticate, BackendClient, APP_BASE } from './BackendClient';
import { Role, TestUser } from '../src/types';

const createdUserIds = new Set<string>();
const backend = new BackendClient();

async function openDashboard(
  page: Page,
  token: string,
  pageName: string | undefined = undefined,
): Promise<void> {
  await authenticate(page, token);

  await page.goto(APP_BASE);
  await expect(page.getByText(pageName ?? 'Vereinsverwaltung')).toBeVisible({ timeout: 8000 });
}

test.beforeAll(async () => {
  await backend.init();
});

function makeTestContextOnlyUser() {
  let ctx: { user: TestUser; token: string };
  return {
    get: () => ctx,
    setup: async (role: Role) => {
      const user = await backend.createUser(role);
      const token = await backend.loginUser(user.username, user.password);

      createdUserIds.add(user.id);

      ctx = { user, token };
    },
    teardown: async () => {
      await backend.deleteUser(ctx.user.id);
      createdUserIds.delete(ctx.user.id);
    },
  };
}

test.beforeAll(async () => {
  await backend.init();
});

test.afterAll(async () => {
  for (const id of createdUserIds) {
    await backend.deleteUser(id);
  }
});

test.describe('Web page – Configure', () => {
  const tc = makeTestContextOnlyUser();
  test.beforeEach(async () => {
    await tc.setup(Role.ADMIN);
  });
  test.afterEach(async () => {
    await tc.teardown();
    await backend.deleteMailSettings();
  });

  test('Open webpage config', async ({ page }) => {
    await backend.deleteWebPageSettings();
    await openDashboard(page, tc.get().token);
    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await expect(
      page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }),
    ).toBeVisible();
    await page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }).click();
    await expect(
      page.getByRole('heading', { name: 'Webseiteneinstellungen', exact: true }),
    ).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Vereinsnamen' })).toBeVisible();
    await expect(page.getByRole('textbox', { name: 'Vereinsnamen' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Konfiguration speichern' })).toBeVisible();
  });

  test('Change webpage config', async ({ page }) => {
    await backend.deleteWebPageSettings();
    await openDashboard(page, tc.get().token);
    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }).click();
    await page.getByRole('textbox', { name: 'Vereinsnamen' }).click();
    await page.getByRole('textbox', { name: 'Vereinsnamen' }).fill('Test page 2');
    await expect(page.getByRole('button', { name: 'Konfiguration speichern' })).toBeVisible();
    await page.getByRole('button', { name: 'Konfiguration speichern' }).click();
    await expect(
      page.getByRole('alert').filter({ hasText: 'Speichern erfolgreich.' }),
    ).toBeVisible();
    // The name also exists in the (hidden) appearance preview tab, so only match the visible one.
    await expect(page.getByText('Test page 2').filter({ visible: true })).toBeVisible({
      timeout: 1000,
    });
    await expect(page.getByRole('button', { name: 'Zurücksetzen' })).toBeVisible();
    await backend.deleteWebPageSettings();
  });

  test('Reset webpage settings', async ({ page }) => {
    const pageName = await backend.updateWebPageSettings();
    await openDashboard(page, tc.get().token, pageName);

    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await expect(
      page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }),
    ).toBeVisible();
    await page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }).click();
    await expect(
      page.getByRole('heading', { name: 'Webseiteneinstellungen', exact: true }),
    ).toBeVisible();
    await page.getByRole('button', { name: 'Zurücksetzen' }).click();
    await expect(page.getByRole('heading', { name: 'Bestätigung' })).toBeVisible();
    await expect(
      page.getByText(
        'Alle Webseiteneinstellungen (Vereinsname, Logo und Selbstregistrierung) wirklich zurücksetzen?',
      ),
    ).toBeVisible();
    await expect(page.getByRole('button', { name: 'Abbrechen' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Zurücksetzen' })).toBeVisible();
    await page.getByRole('button', { name: 'Zurücksetzen' }).click();
    await expect(
      page.getByRole('alert').filter({ hasText: 'Zurücksetzen erfolgreich.' }),
    ).toBeVisible();
  });

  test('Reset webpage settings also disables self-enrollment', async ({ page }) => {
    const pageName = await backend.updateWebPageSettings();
    await backend.setSelfEnrollmentEnabled(true);
    await openDashboard(page, tc.get().token, pageName);

    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }).click();
    await page.getByRole('tab', { name: 'Selbstregistrierung' }).click();
    await expect(
      page.getByRole('switch', { name: 'Selbstregistrierung aktivieren' }),
    ).toBeChecked();

    await page.getByRole('tab', { name: 'Verein' }).click();
    await page.getByRole('button', { name: 'Zurücksetzen' }).click();
    await page.getByRole('button', { name: 'Zurücksetzen' }).click();
    await expect(
      page.getByRole('alert').filter({ hasText: 'Zurücksetzen erfolgreich.' }),
    ).toBeVisible();
    await page.getByRole('tab', { name: 'Selbstregistrierung' }).click();
    await expect(
      page.getByRole('switch', { name: 'Selbstregistrierung aktivieren' }),
    ).not.toBeChecked();
  });

  test('Self-enrollment toggle is disabled with a hint until mail settings are configured', async ({
    page,
  }) => {
    await backend.deleteMailSettings();
    const pageName = await backend.updateWebPageSettings();
    await openDashboard(page, tc.get().token, pageName);
    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }).click();
    await page.getByRole('tab', { name: 'Selbstregistrierung' }).click();

    const toggle = page.getByRole('switch', { name: 'Selbstregistrierung aktivieren' });
    await expect(toggle).toBeVisible();
    await expect(toggle).toBeDisabled();
    await expect(page.getByText(/benötigt konfigurierte E-Mail-Einstellungen/)).toBeVisible();

    await backend.updateMailSettings();
    await page.reload();
    await expect(page.getByText(pageName)).toBeVisible({ timeout: 8000 });
    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }).click();
    await page.getByRole('tab', { name: 'Selbstregistrierung' }).click();
    await expect(
      page.getByRole('switch', { name: 'Selbstregistrierung aktivieren' }),
    ).toBeEnabled();
    await expect(page.getByText(/benötigt konfigurierte E-Mail-Einstellungen/)).not.toBeVisible();
    await backend.deleteWebPageSettings();
  });

  test('Club tab only shows name, logo and the actions', async ({ page }) => {
    const pageName = await backend.updateWebPageSettings();
    await openDashboard(page, tc.get().token, pageName);
    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }).click();

    await expect(page.getByRole('tab', { name: 'Verein' })).toHaveAttribute(
      'aria-selected',
      'true',
    );
    await expect(page.getByRole('textbox', { name: 'Vereinsnamen' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Konfiguration speichern' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Zurücksetzen' })).toBeVisible();
    await expect(
      page.getByRole('switch', { name: 'Selbstregistrierung aktivieren' }),
    ).not.toBeVisible();
    await expect(page.getByRole('textbox', { name: 'Erlaubte Domains' })).not.toBeVisible();

    await backend.deleteWebPageSettings();
  });

  test('Self-enrollment tab shows the form settings only while the switch is on', async ({
    page,
  }) => {
    await backend.updateMailSettings();
    const pageName = await backend.updateWebPageSettings();
    await openDashboard(page, tc.get().token, pageName);
    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }).click();
    await page.getByRole('tab', { name: 'Selbstregistrierung' }).click();

    const toggle = page.getByRole('switch', { name: 'Selbstregistrierung aktivieren' });
    await expect(toggle).not.toBeChecked();
    await expect(page.getByRole('textbox', { name: 'Erlaubte Domains' })).not.toBeVisible();
    await expect(page.getByRole('textbox', { name: 'Öffentlicher Link' })).not.toBeVisible();
    await expect(page.locator('.ProseMirror')).toHaveCount(0);

    await toggle.check();
    await expect(page.getByRole('textbox', { name: 'Öffentlicher Link' })).toBeVisible();
    await expect(page.getByRole('textbox', { name: 'Erlaubte Domains' })).toBeVisible();
    await expect(page.locator('.ProseMirror')).toBeVisible();

    await toggle.uncheck();
    await expect(page.getByRole('textbox', { name: 'Erlaubte Domains' })).not.toBeVisible();

    await backend.deleteWebPageSettings();
  });

  test('Saving the club tab does not save an unsaved switch of the other tab', async ({ page }) => {
    await backend.updateMailSettings();
    const pageName = await backend.updateWebPageSettings();
    await openDashboard(page, tc.get().token, pageName);
    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }).click();

    await page.getByRole('tab', { name: 'Selbstregistrierung' }).click();
    await page.getByRole('switch', { name: 'Selbstregistrierung aktivieren' }).check();

    await page.getByRole('tab', { name: 'Verein' }).click();
    await page.getByRole('textbox', { name: 'Vereinsnamen' }).fill('Anderer Name');
    await page.getByRole('button', { name: 'Konfiguration speichern' }).click();
    await expect(
      page.getByRole('alert').filter({ hasText: 'Speichern erfolgreich.' }),
    ).toBeVisible();

    const saved = await (await page.request.get(`${APP_BASE}/api/web-page-config`)).json();
    expect(saved.pageName).toBe('Anderer Name');
    expect((await backend.getEnrollFormSettings()).selfEnrollmentEnabled).toBe(false);

    await page.getByRole('tab', { name: 'Selbstregistrierung' }).click();
    await expect(
      page.getByRole('switch', { name: 'Selbstregistrierung aktivieren' }),
    ).toBeChecked();

    await backend.deleteWebPageSettings();
  });

  test('Legal text can be edited and shows up in the public form', async ({ page, browser }) => {
    const pageName = await backend.updateWebPageSettings();
    await backend.setSelfEnrollmentEnabled(true);
    await openDashboard(page, tc.get().token, pageName);

    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }).click();
    await page.getByRole('tab', { name: 'Selbstregistrierung' }).click();
    await expect(page.getByRole('textbox', { name: 'Einbettungscode' })).toBeVisible();

    await page.locator('.ProseMirror').click();
    await page.keyboard.type('Bitte beachte unsere Hinweise');
    await page.getByRole('textbox', { name: 'Erlaubte Domains' }).fill('https://club.example');
    await page.getByRole('button', { name: 'Selbstregistrierung speichern' }).click();
    await expect(
      page.getByRole('alert').filter({ hasText: 'Speichern erfolgreich.' }),
    ).toBeVisible();

    const publicContext = await browser.newContext();
    const publicPage = await publicContext.newPage();
    await publicPage.goto('/enroll');
    await expect(publicPage.getByText('Bitte beachte unsere Hinweise')).toBeVisible();
    await expect(publicPage.getByRole('checkbox')).toBeVisible();
    await publicContext.close();

    await backend.setEnrollFormSettings('', '');
    await backend.deleteMailSettings();
    await backend.deleteWebPageSettings();
  });

  test('Invalid embed domain is rejected', async ({ page }) => {
    const pageName = await backend.updateWebPageSettings();
    await backend.setSelfEnrollmentEnabled(true);
    await openDashboard(page, tc.get().token, pageName);

    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }).click();
    await page.getByRole('tab', { name: 'Selbstregistrierung' }).click();
    await page.getByRole('textbox', { name: 'Erlaubte Domains' }).fill('club.example/path');
    await page.getByRole('button', { name: 'Selbstregistrierung speichern' }).click();

    await expect(page.getByRole('alert').filter({ hasText: 'Ungültige Eingabe' })).toBeVisible();

    await backend.deleteMailSettings();
    await backend.deleteWebPageSettings();
  });

  test('Show changed webpage name', async ({ page }) => {
    const pageName = await backend.updateWebPageSettings();
    await page.goto('http://localhost/');
    await expect(
      page.getByRole('heading', { name: `${pageName} Vereinsverwaltung` }),
    ).toBeVisible();
    await expect(
      page.getByText(`© ${new Date().getFullYear()} ${pageName} Vereinsverwaltung`),
    ).toBeVisible();
    await openDashboard(page, tc.get().token, pageName);
    await expect(page.getByText(pageName.substring(0, 1), { exact: true })).toBeVisible();
    await backend.deleteWebPageSettings();
  });
});
