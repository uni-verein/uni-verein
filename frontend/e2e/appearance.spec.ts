import { test, expect, Page } from '@playwright/test';
import { authenticate, BackendClient, APP_BASE } from './BackendClient';
import { Role } from '../src/types';
import { hexToRgb } from '../src/theme/colorMath';
import { darkenSidebarColor, sidebarColorFromPrimary } from '../src/theme/deriveBrandColors';

const backend = new BackendClient();
const createdUserIds = new Set<string>();

const PETROL = 'rgb(15, 118, 110)';
const COBALT = 'rgb(47, 85, 196)';
const WHITE = 'rgb(255, 255, 255)';

function rgbOf(hex: string) {
  const [r, g, b] = hexToRgb(hex);
  return `rgb(${r}, ${g}, ${b})`;
}

test.beforeAll(async () => {
  await backend.init();
});

test.afterAll(async () => {
  for (const id of createdUserIds) {
    await backend.deleteUser(id);
  }
});

async function loginAsAdmin(page: Page) {
  const user = await backend.createUser(Role.ADMIN);
  createdUserIds.add(user.id);
  const token = await backend.loginUser(user.username, user.password);
  await authenticate(page, token);
}

async function openAppearanceTab(page: Page) {
  await page.goto(APP_BASE);
  await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
  await page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }).click();
  await expect(
    page.getByRole('heading', { name: 'Webseiteneinstellungen', exact: true }),
  ).toBeVisible();
  await page.getByRole('tab', { name: 'Darstellung' }).click();
  await expect(page.getByRole('heading', { name: 'Hauptfarbe' })).toBeVisible();
}

function tabIndicatorColor(page: Page) {
  return page
    .locator('.MuiTabs-indicator')
    .first()
    .evaluate((el) => getComputedStyle(el).backgroundColor);
}

function drawerBackground(page: Page) {
  return page
    .locator('.MuiDrawer-paper')
    .first()
    .evaluate((el) => getComputedStyle(el).backgroundColor);
}

function activeItemText(page: Page) {
  return page
    .locator('.MuiDrawer-paper [aria-current="page"]')
    .first()
    .evaluate((el) => getComputedStyle(el).color);
}

test.describe('Appearance settings', () => {
  let createdConfig = false;

  test.beforeEach(async () => {
    createdConfig = await backend.ensureWebPageSettings('Farbenverein');
    await backend.setAppearance(null);
  });

  test.afterEach(async () => {
    await backend.setAppearance(null);
    if (createdConfig) {
      await backend.deleteWebPageSettings();
    }
  });

  test('defaults to cobalt blue and a light sidebar', async ({ page }) => {
    await loginAsAdmin(page);
    await openAppearanceTab(page);

    await expect(page.getByRole('button', { name: 'Kobaltblau' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
    await expect(
      page.getByRole('button', { name: 'Automatisch (hell oder dunkel wie die App)' }),
    ).toHaveAttribute('aria-pressed', 'true');
    await expect(page.getByRole('textbox', { name: 'Eigene Farbe (Hex)' })).toHaveValue('#2f55c4');
    expect(await drawerBackground(page)).toBe(WHITE);
  });

  test('saving a preset recolors the app, the login page and survives a reload', async ({
    page,
    browser,
  }) => {
    await loginAsAdmin(page);
    await openAppearanceTab(page);

    await page.getByRole('button', { name: 'Petrol' }).click();
    await expect(page.getByText('Ungespeicherte Änderungen')).toBeVisible();
    await page.getByRole('button', { name: 'Farben speichern' }).click();
    await expect(page.getByRole('alert').filter({ hasText: 'Farben gespeichert.' })).toBeVisible();
    await expect(page.getByText('Ungespeicherte Änderungen')).toBeHidden();

    await expect(page.getByRole('button', { name: 'Farben speichern' })).toBeDisabled();
    await expect.poll(() => tabIndicatorColor(page)).toBe(PETROL);

    await page.reload();
    await page.getByRole('button', { name: 'Einstellungen', exact: true }).click();
    await page.getByRole('button', { name: 'Webseiteneinstellungen', exact: true }).click();
    await page.getByRole('tab', { name: 'Darstellung' }).click();
    await expect(page.getByRole('button', { name: 'Petrol' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );

    const anonymous = await browser.newContext();
    const loginPage = await anonymous.newPage();
    await loginPage.goto(APP_BASE);
    const loginButton = loginPage.getByRole('button', { name: 'Anmelden' });
    await expect(loginButton).toBeVisible();
    expect(await loginButton.evaluate((el) => getComputedStyle(el).backgroundColor)).toBe(PETROL);
    await anonymous.close();
  });

  test('a custom hex value is validated and applied to the preview', async ({ page }) => {
    await loginAsAdmin(page);
    await openAppearanceTab(page);

    const hex = page.getByRole('textbox', { name: 'Eigene Farbe (Hex)' });
    await hex.fill('blau');
    await expect(page.getByText('Bitte sechs Ziffern oder Buchstaben von 0 bis F')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Farben speichern' })).toBeDisabled();

    await hex.fill('#a32d4a');
    await expect(page.getByText('Bitte sechs Ziffern oder Buchstaben von 0 bis F')).toBeHidden();
    await expect(page.getByRole('button', { name: 'Bordeaux' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
    await expect(page.getByRole('button', { name: 'Farben speichern' })).toBeEnabled();
  });

  test('a too light main color shows a contrast warning', async ({ page }) => {
    await loginAsAdmin(page);
    await openAppearanceTab(page);

    await page.getByRole('textbox', { name: 'Eigene Farbe (Hex)' }).fill('#ffe680');
    await expect(page.getByText('Zu hell für weißen Text', { exact: true })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Farben speichern' })).toBeDisabled();
    await expect(page.getByText('Diese Hauptfarbe ist zu hell für weißen Text.')).toBeVisible();

    await page.getByRole('button', { name: 'Petrol' }).click();
    await expect(page.getByText('Zu hell für weißen Text', { exact: true })).toBeHidden();
    await expect(page.getByRole('button', { name: 'Farben speichern' })).toBeEnabled();
  });

  test('a mid tone sidebar color cannot be saved', async ({ page }) => {
    await loginAsAdmin(page);
    await openAppearanceTab(page);

    await page.getByRole('button', { name: 'Eigene Farbe', exact: true }).click();
    await page.getByRole('textbox', { name: 'Farbe der Seitenleiste (Hex)' }).fill('#808080');
    await expect(page.getByText('Mittlerer Farbton, schwer lesbar')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Farben speichern' })).toBeDisabled();

    await page.getByRole('textbox', { name: 'Farbe der Seitenleiste (Hex)' }).fill('#101c3b');
    await expect(page.getByRole('button', { name: 'Farben speichern' })).toBeEnabled();
  });

  test('the server rejects colors that are too light even when sent directly', async () => {
    await expect(backend.setAppearance('#ffe680')).rejects.toThrow(/400/);
    await expect(backend.setAppearance(null, '#808080')).rejects.toThrow(/400/);
  });

  test('the automatic sidebar follows the light and dark mode of the app', async ({ page }) => {
    await loginAsAdmin(page);
    await page.emulateMedia({ colorScheme: 'light' });
    await openAppearanceTab(page);

    expect(await drawerBackground(page)).toBe(WHITE);
    const lightText = await activeItemText(page);

    await page.emulateMedia({ colorScheme: 'dark' });
    await expect.poll(() => drawerBackground(page)).toBe('rgb(30, 30, 30)');
    const darkText = await activeItemText(page);
    expect(darkText).not.toBe(lightText);

    const sidebarItem = page
      .locator('.MuiDrawer-paper .MuiListItemButton-root:not(.Mui-selected)')
      .first();
    const darkSidebarText = await sidebarItem.evaluate((el) => getComputedStyle(el).color);
    expect(darkSidebarText).toMatch(/^rgb\((1[5-9]\d|2\d\d), /);
  });

  test('a custom dark sidebar keeps light menu text and is darkened in dark mode', async ({
    page,
  }) => {
    await loginAsAdmin(page);
    await page.emulateMedia({ colorScheme: 'light' });
    await openAppearanceTab(page);

    await page.getByRole('button', { name: 'Eigene Farbe', exact: true }).click();
    await expect(page.getByRole('textbox', { name: 'Farbe der Seitenleiste (Hex)' })).toBeVisible();
    await page.getByRole('button', { name: 'Farben speichern' }).click();
    await expect(page.getByRole('alert').filter({ hasText: 'Farben gespeichert.' })).toBeVisible();

    const sidebarItem = page
      .locator('.MuiDrawer-paper .MuiListItemButton-root:not(.Mui-selected)')
      .first();
    for (const scheme of ['light', 'dark'] as const) {
      await page.emulateMedia({ colorScheme: scheme });
      await expect
        .poll(() => drawerBackground(page))
        .toBe(rgbOf(scheme === 'light' ? '#101c3b' : darkenSidebarColor('#101c3b')));
      const text = await sidebarItem.evaluate((el) => getComputedStyle(el).color);
      expect(text).toMatch(/^rgb\((1[5-9]\d|2\d\d), /);
    }
  });

  test('the sidebar follows the main color when chosen and keeps following it', async ({
    page,
  }) => {
    await loginAsAdmin(page);
    await page.emulateMedia({ colorScheme: 'light' });
    await openAppearanceTab(page);

    await page.getByRole('button', { name: 'Bordeaux' }).click();
    await page.getByRole('button', { name: 'Zur Hauptfarbe' }).click();
    await page.getByRole('button', { name: 'Farben speichern' }).click();
    await expect(page.getByRole('alert').filter({ hasText: 'Farben gespeichert.' })).toBeVisible();
    await expect.poll(() => drawerBackground(page)).toBe(rgbOf(sidebarColorFromPrimary('#a32d4a')));

    await page.reload();
    await openAppearanceTab(page);
    await expect(page.getByRole('button', { name: 'Zur Hauptfarbe' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );

    await page.getByRole('button', { name: 'Petrol' }).click();
    await expect(page.getByRole('button', { name: 'Zur Hauptfarbe' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
    await page.getByRole('button', { name: 'Farben speichern' }).click();
    await expect(page.getByRole('alert').filter({ hasText: 'Farben gespeichert.' })).toBeVisible();
    await expect.poll(() => drawerBackground(page)).toBe(rgbOf(sidebarColorFromPrimary('#0f766e')));
  });

  test('a custom sidebar color is stored and applied', async ({ page }) => {
    await loginAsAdmin(page);
    await openAppearanceTab(page);

    await page.getByRole('button', { name: 'Eigene Farbe', exact: true }).click();
    await page.getByRole('textbox', { name: 'Farbe der Seitenleiste (Hex)' }).fill('#f4efe4');
    await page.getByRole('button', { name: 'Farben speichern' }).click();
    await expect(page.getByRole('alert').filter({ hasText: 'Farben gespeichert.' })).toBeVisible();

    await expect.poll(() => drawerBackground(page)).toBe('rgb(244, 239, 228)');
    const sidebarItem = page
      .locator('.MuiDrawer-paper .MuiListItemButton-root:not(.Mui-selected)')
      .first();
    const text = await sidebarItem.evaluate((el) => getComputedStyle(el).color);
    expect(text).toMatch(/^rgb\(\d{1,2}, /);
  });

  test('default colors restore the standard look', async ({ page }) => {
    await backend.setAppearance('#6a45c9', '#101c3b');
    await loginAsAdmin(page);
    await openAppearanceTab(page);

    await expect(page.getByRole('button', { name: 'Violett' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
    await page.getByRole('button', { name: 'Standardfarben' }).click();
    await expect(
      page.getByRole('alert').filter({ hasText: 'Standardfarben wiederhergestellt.' }),
    ).toBeVisible();

    await expect(page.getByRole('button', { name: 'Kobaltblau' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
    await expect.poll(() => drawerBackground(page)).toBe(WHITE);
    await expect.poll(() => tabIndicatorColor(page)).toBe(COBALT);
  });
});
