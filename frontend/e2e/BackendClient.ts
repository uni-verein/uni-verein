import { Page, request } from '@playwright/test';
import {
  BulkMail,
  CalendarEvent,
  CalendarEventPayload,
  CalendarEventVisibility,
  Gender,
  IncomeCategory,
  IncomePayload,
  IncomeRow,
  IncomeSource,
  Interval,
  Link,
  MemberApiResult,
  MemberPayload,
  ReceiptApiResult,
  ReceiptCategoryApiResult,
  Role,
  SidebarSettings,
  TaskWithinTheClub,
  TestUser,
} from '../src/types';
import { totpCode } from './totp';

export const API_BASE = process.env.API_BASE_URL ?? 'http://localhost:80/api';
export const APP_BASE = process.env.APP_BASE_URL ?? 'http://localhost:80';
export const PAPERCUT_BASE = process.env.PAPERCUT_BASE_URL ?? 'http://localhost:8080';
const ADMIN_USER = process.env.TEST_ADMIN_USER ?? 'Admin';
const ADMIN_PASS = process.env.TEST_ADMIN_PASS ?? 'Playwright-Admin-1!';
export const ADMIN_EMAIL = process.env.TEST_ADMIN_EMAIL ?? 'owner@example.org';
const SETUP_TOKEN = process.env.TEST_SETUP_TOKEN ?? 'playwright-setup-token';

export async function authenticate(page: Page, token: string) {
  await page
    .context()
    .addCookies([{ name: 'uv_auth', value: token, url: APP_BASE, httpOnly: true }]);
}

export class BackendClient {
  private adminToken: string | null = null;

  // The ids of the default member categories differ per installation, so they are looked up by key in init().
  defaultMemberCategories = {
    student: '',
    alumni: '',
    other: '',
    all: '',
    boardOfDirectors: '',
  };

  async init() {
    const ctx = await request.newContext({ baseURL: API_BASE });
    const status = await ctx.get('/api/setup/status');
    if (status.ok() && (await status.json()).needsSetup) {
      const setup = await ctx.post('/api/setup', {
        data: {
          token: SETUP_TOKEN,
          username: ADMIN_USER,
          email: ADMIN_EMAIL,
          password: ADMIN_PASS,
        },
      });
      if (!setup.ok()) {
        throw new Error(`Initial setup failed: ${setup.status()} ${await setup.text()}`);
      }
    }
    const res = await ctx.post('/api/auth/login', {
      data: { username: ADMIN_USER, password: ADMIN_PASS },
    });
    if (!res.ok()) {
      throw new Error(`Admin-Login failed: ${res.status()} ${await res.text()}`);
    }
    const body = await res.json();
    this.adminToken = body.token ?? body.accessToken ?? body.jwt;
    await ctx.dispose();
    await this.loadDefaultMemberCategories();
  }

  private async loadDefaultMemberCategories() {
    const ctx = await this.ctx();
    const res = await ctx.get('/api/member-categories');
    if (!res.ok()) {
      throw new Error(`Member categories could not be loaded: ${res.status()} ${await res.text()}`);
    }
    const items: { id: string; category: string }[] = (await res.json()).items;
    const idOf = (key: string) => {
      const found = items.find((c) => c.category === key);
      if (!found) {
        throw new Error(`Default member category ${key} not found`);
      }
      return found.id;
    };
    this.defaultMemberCategories = {
      student: idOf('STUDENT'),
      alumni: idOf('ALUMNI'),
      other: idOf('OTHER'),
      all: idOf('ALL'),
      boardOfDirectors: idOf('BOARD_OF_DIRECTORS'),
    };
    await ctx.dispose();
  }

  private async ctx() {
    return await request.newContext({
      baseURL: API_BASE,
      extraHTTPHeaders: {
        Authorization: `Bearer ${this.adminToken}`,
        'Content-Type': 'application/json',
      },
    });
  }

  private async userCtx(userToken: string) {
    return await request.newContext({
      baseURL: API_BASE,
      extraHTTPHeaders: {
        Authorization: `Bearer ${userToken}`,
        'Content-Type': 'application/json',
      },
    });
  }

  async createUser(role: Role, email?: string): Promise<TestUser> {
    const ctx = await this.ctx();
    const username = `playwright_${role.toLowerCase()}_${Date.now()}`;
    const password = 'Test-123456-Ab!';

    const res = await ctx.post('/api/users', {
      data: { username, password, role, email },
    });
    if (!res.ok()) {
      throw new Error(`User creation failed: ${res.status()} ${await res.text()}`);
    }
    const body = await res.json();
    await ctx.dispose();

    return { id: body.id, username, password, role };
  }

  async deleteUser(userId: string) {
    const ctx = await this.ctx();
    await ctx.delete(`/api/users/${userId}`);
    await ctx.dispose();
  }

  async createMember(member: MemberPayload): Promise<MemberApiResult> {
    const ctx = await this.ctx();

    const res = await ctx.post('/api/members', {
      data: member,
    });
    if (!res.ok()) {
      throw new Error(`Member creation failed: ${res.status()} ${await res.text()}`);
    }
    const body = await res.json();
    await ctx.dispose();
    return body;
  }

  async createTestMember(overrides: MemberPayload = {}): Promise<MemberApiResult> {
    return this.createMember({
      academicDegree: null,
      birthday: '2026-03-14T23:00:00.000Z',
      city: 'Kiel',
      countryCode: 'DE',
      contributionPlanId: null,
      courseOfStudy: '',
      email: 'test_1774694157026@test.de',
      bulkMail: BulkMail.ALLOWED,
      endOfStudies: '2026-02-28T23:00:00.000Z',
      entryDate: '2025-03-20T10:35:53.998Z',
      exitDate: '2026-03-19T23:00:00.000Z',
      firstName: 'Test',
      gender: Gender.DIVERSE,
      iban: 'DE40998929246819178888',
      bic: 'DEUTDEDEXXX',
      id: '00000000-0000-0000-0000-000000000000',
      lastName: 'Tester',
      memberCategoryId: this.defaultMemberCategories.other,
      memberNumber: 1,
      middleName: '',
      phone: '',
      postalCode: '24103',
      sepaConsent: '2026-03-15T23:00:00.000Z',
      startOfStudies: '2025-02-28T23:00:00.000Z',
      street: 'Teststr. 3',
      taskWithinTheClub: TaskWithinTheClub.MEMBER,
      ...overrides,
    });
  }

  async deleteMember(memberId: string): Promise<void> {
    const ctx = await this.ctx();

    const res = await ctx.delete('/api/members/' + memberId);
    if (!res.ok()) {
      throw new Error(`Member deletion failed: ${res.status()} ${await res.text()}`);
    }
    await ctx.dispose();
  }

  async createMemberAsUser(member: MemberPayload, userToken: string): Promise<void> {
    const ctx = await this.userCtx(userToken);

    const res = await ctx.post('/api/members', {
      data: member,
    });
    if (!res.ok()) {
      throw new Error(`Failed to create member: ${res.status()} ${await res.text()}`);
    }
    await ctx.dispose();
  }

  async softDeleteMember(userToken: string) {
    const ctx = await this.userCtx(userToken);
    const res = await ctx.get('/api/members');
    if (res.ok()) {
      const result = await res.json();
      for (const member of result.items) {
        await ctx.delete('/api/members/' + member.id);
      }
    }
    await ctx.dispose();
  }

  async deleteAllMember(): Promise<void> {
    const ctx = await this.ctx();

    const res = await ctx.get('/api/members?limit=300');
    if (res.ok()) {
      const result = await res.json();
      for (const member of result.items) {
        await ctx.delete('/api/members/' + member.id);
      }
    }
    await ctx.dispose();
  }

  async deleteAllContributionPlans(): Promise<void> {
    const ctx = await this.ctx();

    const res = await ctx.get('/api/contribution-plans');
    if (res.ok()) {
      const result = await res.json();
      for (const contributionPlan of result.items) {
        if (contributionPlan.name != 'Default') {
          await ctx.delete('/api/contribution-plans/' + contributionPlan.id);
        }
      }
    }
    await ctx.dispose();
  }

  async createContributionPlan(): Promise<string> {
    const ctx = await this.ctx();
    const contributionPlan = `playwright_${Date.now()}`;

    const res = await ctx.post('/api/contribution-plans', {
      data: {
        name: contributionPlan,
        amount: 8000,
        interval: Interval.MONTHLY,
      },
    });
    if (!res.ok()) {
      throw new Error(`Failed to create contribution plan: ${res.status()} ${await res.text()}`);
    }
    await ctx.dispose();

    return contributionPlan;
  }

  async createTestMemberCategory(): Promise<string> {
    const ctx = await this.ctx();
    const memberCategory = `test`;

    const res = await ctx.post('/api/member-categories', {
      data: {
        name: memberCategory,
        category: 'TEST',
      },
    });
    if (!res.ok()) {
      throw new Error(`Failed to create member category: ${res.status()} ${await res.text()}`);
    }
    await ctx.dispose();

    return memberCategory;
  }

  async deleteTestMemberCategory(): Promise<void> {
    const ctx = await this.ctx();

    const res = await ctx.get('/api/member-categories');
    if (res.ok()) {
      const result = await res.json();
      for (const contributionPlan of result.items) {
        if (contributionPlan.name === 'test' || contributionPlan.name === 'main') {
          await ctx.delete('/api/member-categories/' + contributionPlan.id);
        }
      }
    }
    await ctx.dispose();
  }

  async updateMailSettings(): Promise<void> {
    const ctx = await this.ctx();

    const res = await ctx.put('/api/mail', {
      data: {
        smtpServer: 'papercut',
        port: 2525,
        imapServer: 'papercut',
        imapPort: 2525,
        username: 'test',
        password: 'test',
        fromMail: 'noreply@test.de',
        fromName: 'Vorstand Test',
        enableSsl: false,
      },
    });
    if (!res.ok()) {
      throw new Error(`Failed to create mail settings: ${res.status()} ${await res.text()}`);
    }
    await ctx.dispose();
  }

  async deleteMailSettings(): Promise<void> {
    const ctx = await this.ctx();

    const res = await ctx.get('/api/mail');
    if (res.ok()) {
      const result = await res.json();
      await ctx.delete('/api/mail/' + result.id);
    }
    await ctx.dispose();
  }

  async ensureWebPageSettings(pageName: string): Promise<boolean> {
    const ctx = await this.ctx();
    const existing = await ctx.get('/api/web-page-config');
    await ctx.dispose();
    if (existing.ok()) {
      return false;
    }
    await this.updateWebPageSettings(pageName);
    return true;
  }

  async updateWebPageSettings(pageName = 'Test web page'): Promise<string> {
    const ctx = await this.ctx();
    const res = await ctx.put('/api/web-page-config', {
      data: {
        pageName,
      },
    });
    if (!res.ok()) {
      throw new Error(`Failed to create webpage settings: ${res.status()} ${await res.text()}`);
    }
    await ctx.dispose();
    return pageName;
  }

  async setAppearance(
    primaryColor: string | null,
    sidebarColor: string | null = null,
  ): Promise<void> {
    const ctx = await this.ctx();
    const res = await ctx.put('/api/web-page-config/appearance', {
      data: { primaryColor, sidebarColor },
    });
    if (!res.ok()) {
      throw new Error(`Failed to set appearance: ${res.status()} ${await res.text()}`);
    }
    await ctx.dispose();
  }

  async deleteWebPageSettings(): Promise<void> {
    const ctx = await this.ctx();

    const res = await ctx.get('/api/web-page-config');
    if (res.ok()) {
      const result = await res.json();
      await ctx.delete('/api/web-page-config/' + result.id);
    }
    await ctx.dispose();
  }

  async getEnrollFormSettings(): Promise<{
    selfEnrollmentEnabled: boolean;
    legalText: string;
    embedAllowedOrigins: string;
  }> {
    const ctx = await this.ctx();
    const res = await ctx.get('/api/enroll-form-settings');
    if (!res.ok()) {
      throw new Error(`Failed to read enroll form settings: ${res.status()} ${await res.text()}`);
    }
    const result = await res.json();
    await ctx.dispose();
    return result;
  }

  async setEnrollFormSettings(legalText: string, embedAllowedOrigins = ''): Promise<void> {
    const current = await this.getEnrollFormSettings();
    await this.putEnrollFormSettings({
      selfEnrollmentEnabled: current.selfEnrollmentEnabled,
      legalText,
      embedAllowedOrigins,
    });
  }

  private async putEnrollFormSettings(data: {
    selfEnrollmentEnabled: boolean;
    legalText: string;
    embedAllowedOrigins: string;
  }): Promise<void> {
    const ctx = await this.ctx();
    const res = await ctx.put('/api/enroll-form-settings', { data });
    if (!res.ok()) {
      throw new Error(`Failed to set enroll form settings: ${res.status()} ${await res.text()}`);
    }
    await ctx.dispose();
  }

  async updateLinkSettings(): Promise<void> {
    const ctx = await this.ctx();
    const res = await ctx.post(`/api/link`, {
      data: JSON.stringify({
        link: 'http://localhost:8080',
        name: 'Dateien',
        icon: '',
      }),
    });
    if (!res.ok()) {
      throw new Error(`Failed to create link settings: ${res.status()}`);
    }
    await ctx.dispose();
  }

  async deleteLinkSettings(): Promise<void> {
    const ctx = await this.ctx();

    let res = await ctx.get('/api/link');
    if (res.ok()) {
      const response = await res.json();

      for (const item of response.items) {
        res = await ctx.delete('/api/link/' + item.id);
        if (!res.ok()) {
          throw new Error(`Failed to deleted link settings: ${res.status()}`);
        }
      }
    }

    await ctx.dispose();
  }

  async createLinkSettings(link: Link): Promise<void> {
    const ctx = await this.ctx();

    const res = await ctx.post(`/api/link`, {
      data: JSON.stringify({
        link: link.link,
        name: link.name,
        icon: link.icon,
      }),
    });

    if (!res.ok()) {
      throw new Error(`Failed to create link settings: ${res.status()}`);
    }

    await ctx.dispose();
  }

  async setSelfEnrollmentEnabled(enabled: boolean): Promise<void> {
    if (enabled) {
      await this.updateMailSettings();
    }

    const ctx = await this.ctx();
    const existing = await ctx.get('/api/web-page-config');
    await ctx.dispose();
    if (!existing.ok()) {
      await this.updateWebPageSettings();
    }

    const current = await this.getEnrollFormSettings();
    await this.putEnrollFormSettings({ ...current, selfEnrollmentEnabled: enabled });
  }

  async loginUser(username: string, password: string): Promise<string> {
    const ctx = await request.newContext({ baseURL: API_BASE });
    const res = await ctx.post('/api/auth/login', {
      data: { username, password },
    });
    if (!res.ok()) {
      throw new Error(`Login failed for ${username}: ${res.status()}`);
    }
    const body = await res.json();
    await ctx.dispose();
    return body.token ?? body.accessToken ?? body.jwt;
  }

  async enableTwoFactor(
    userToken: string,
    password: string,
  ): Promise<{ secret: string; recoveryCodes: string[]; token: string }> {
    const ctx = await this.userCtx(userToken);

    const setup = await ctx.post('/api/users/account/2fa/setup', { data: { password } });
    if (!setup.ok()) {
      throw new Error(`2FA setup failed: ${setup.status()} ${await setup.text()}`);
    }
    const { secret } = await setup.json();

    const enable = await ctx.post('/api/users/account/2fa/enable', {
      data: { code: totpCode(secret) },
    });
    if (!enable.ok()) {
      throw new Error(`2FA enable failed: ${enable.status()} ${await enable.text()}`);
    }
    const { recoveryCodes } = await enable.json();
    const cookie = enable
      .headersArray()
      .find((h) => h.name.toLowerCase() === 'set-cookie' && h.value.startsWith('uv_auth='));
    if (!cookie) {
      throw new Error('2FA enable returned no session cookie');
    }
    const token = cookie.value.split(';')[0].slice('uv_auth='.length);
    await ctx.dispose();

    return { secret, recoveryCodes, token };
  }

  async startTwoFactorSetup(userToken: string, password?: string): Promise<number> {
    const ctx = await this.userCtx(userToken);
    const res = await ctx.post('/api/users/account/2fa/setup', {
      data: password === undefined ? {} : { password },
    });
    const status = res.status();
    await ctx.dispose();
    return status;
  }

  async setSidebarSettings(settings: SidebarSettings) {
    const ctx = await this.ctx();

    if (settings.showMail) {
      const res = await ctx.put('/api/mail', {
        data: JSON.stringify({
          smtpServer: 'test',
          port: 587,
          imapServer: 'test',
          imapPort: 587,
          username: 'test',
          password: 'test',
          fromMail: 'test@test.de',
        }),
      });
      if (!res.ok()) {
        throw new Error(`Failed to set mail settings: ${res.status()}`);
      }
    } else {
      let res = await ctx.get('/api/mail');
      if (res.ok()) {
        res = await ctx.delete('/api/mail/' + (await res.json()).id);
        if (!res.ok()) {
          throw new Error(`Failed to set mail settings: ${res.status()}`);
        }
      }
    }

    if (settings.showSepa) {
      const res = await ctx.put('/api/creditor-config', {
        data: JSON.stringify({
          name: 'test',
          iban: 'iban',
          bic: 'bic',
          creditorId: 'test',
          streetNameAndNumber: 'test',
          postCode: '24103',
          cityName: 'test',
          countryCode: 'DE',
        }),
      });
      if (!res.ok()) {
        throw new Error(`Failed to set creditor settings: ${res.status()}`);
      }
    } else {
      let res = await ctx.get('/api/creditor-config');
      if (res.ok()) {
        res = await ctx.delete('/api/creditor-config/' + (await res.json()).id);
        if (!res.ok()) {
          throw new Error(`Failed to set creditor settings: ${res.status()}`);
        }
      }
    }

    if (settings.links.length > 0) {
      await this.createLinkSettings({
        id: null,
        link: settings.links[0].link,
        name: settings.links[0].name,
        icon: settings.links[0].icon,
      });
    } else {
      await this.deleteLinkSettings();
    }

    await ctx.dispose();
  }

  async getSidebarSettings(): Promise<SidebarSettings> {
    const ctx = await this.ctx();
    const res = await ctx.get('/api/web-page-config/sidebar');
    const body = await res.json();
    await ctx.dispose();
    return body;
  }

  async createReceiptCategory(
    name = 'playwright_test_category',
  ): Promise<ReceiptCategoryApiResult> {
    const ctx = await this.ctx();
    const res = await ctx.post('/api/receipt-categories', { data: { name } });
    if (!res.ok()) {
      throw new Error(`Receipt category creation failed: ${res.status()} ${await res.text()}`);
    }
    const body = await res.json();
    await ctx.dispose();
    return body;
  }

  async deleteAllReceiptCategories(): Promise<void> {
    const ctx = await this.ctx();
    const res = await ctx.get('/api/receipt-categories');
    if (res.ok()) {
      const result = await res.json();
      for (const category of result.items) {
        await ctx.delete(`/api/receipt-categories/${category.id}`);
      }
    }
    await ctx.dispose();
  }

  async createIncomeCategory(name = 'playwright_income_category'): Promise<IncomeCategory> {
    const ctx = await this.ctx();
    const res = await ctx.post('/api/income-categories', { data: { name } });
    if (!res.ok()) {
      throw new Error(`Income category creation failed: ${res.status()} ${await res.text()}`);
    }
    const body = await res.json();
    await ctx.dispose();
    return body;
  }

  async deleteAllIncomeCategories(): Promise<void> {
    const ctx = await this.ctx();
    const res = await ctx.get('/api/income-categories');
    if (res.ok()) {
      const result = await res.json();
      for (const category of result.items) {
        await ctx.delete(`/api/income-categories/${category.id}`);
      }
    }
    await ctx.dispose();
  }

  async createIncome(income: IncomePayload): Promise<IncomeRow> {
    const ctx = await this.ctx();
    const res = await ctx.post('/api/income', { data: income });
    if (!res.ok()) {
      throw new Error(`Income creation failed: ${res.status()} ${await res.text()}`);
    }
    const body = await res.json();
    await ctx.dispose();
    return body;
  }

  // Only open incomes can be deleted, so paid ones are reopened first.
  async deleteAllIncome(): Promise<void> {
    const ctx = await this.ctx();
    const res = await ctx.get('/api/income?limit=300&kind=DONATION');
    const categoryRes = await ctx.get('/api/income?limit=300&kind=CATEGORY');
    const rows: IncomeRow[] = [];
    if (res.ok()) rows.push(...(await res.json()).items);
    if (categoryRes.ok()) rows.push(...(await categoryRes.json()).items);
    for (const row of rows.filter((r) => r.source === IncomeSource.MANUAL)) {
      await ctx.post(`/api/income/${row.id}`, { data: { paid: false } });
      await ctx.delete(`/api/income/${row.id}`);
    }
    await ctx.dispose();
  }

  async createTestReceipt(
    token: string,
    overrides: Record<string, string> = {},
  ): Promise<ReceiptApiResult> {
    const ctx = await request.newContext({
      baseURL: API_BASE,
      extraHTTPHeaders: { Authorization: `Bearer ${token}` },
    });
    const fields = {
      amount: '19.99',
      receiptDate: '2026-01-15T00:00:00.000Z',
      vendor: 'Playwright Testhaendler',
      ...overrides,
    };

    const res = await ctx.post('/api/receipts', { multipart: fields });
    if (!res.ok()) {
      throw new Error(`Receipt creation failed: ${res.status()} ${await res.text()}`);
    }
    const body = await res.json();
    await ctx.dispose();
    return body;
  }

  async createTestReceiptWithPdf(
    token: string,
    pdfBytes: Buffer,
    overrides: Record<string, string> = {},
  ): Promise<ReceiptApiResult> {
    const ctx = await request.newContext({
      baseURL: API_BASE,
      extraHTTPHeaders: { Authorization: `Bearer ${token}` },
    });
    const fields = {
      amount: '19.99',
      receiptDate: '2026-01-15T00:00:00.000Z',
      vendor: 'Playwright Testhaendler',
      ...overrides,
    };

    const res = await ctx.post('/api/receipts', {
      multipart: {
        ...fields,
        files: { name: 'receipt.pdf', mimeType: 'application/pdf', buffer: pdfBytes },
      },
    });
    if (!res.ok()) {
      throw new Error(`Receipt creation failed: ${res.status()} ${await res.text()}`);
    }
    const body = await res.json();
    await ctx.dispose();
    return body;
  }

  async getReceiptFile(
    token: string,
    receiptId: string,
    fileId: string,
  ): Promise<{ status: number; contentType: string | undefined; body: Buffer }> {
    const ctx = await this.userCtx(token);
    const res = await ctx.get(`/api/receipts/${receiptId}/files/${fileId}`);
    const status = res.status();
    const contentType = res.headers()['content-type'];
    const body = await res.body();
    await ctx.dispose();
    return { status, contentType, body };
  }

  async deleteAllReceipts(): Promise<void> {
    const ctx = await this.ctx();
    const res = await ctx.get('/api/receipts?limit=300');
    if (res.ok()) {
      const result = await res.json();
      for (const receipt of result.items) {
        await ctx.delete('/api/receipts/' + receipt.id + '/hard');
      }
    }
    await ctx.dispose();
  }

  async setUserSetting(token: string, type: string, enabled: boolean): Promise<void> {
    const ctx = await this.userCtx(token);
    const res = await ctx.put(`/api/users/account/settings/${type}`, { data: { enabled } });
    if (!res.ok()) {
      throw new Error(`Failed to set user setting: ${res.status()} ${await res.text()}`);
    }
    await ctx.dispose();
  }

  // ---------------------------------------------------------------
  // Self-enrollment / pending self-enrollments
  // ---------------------------------------------------------------

  async getPendingSelfEnrollments(): Promise<
    { id: string; firstName: string; lastName: string; email: string }[]
  > {
    const ctx = await this.ctx();
    const res = await ctx.get('/api/pending-self-enrollments?limit=100');
    if (!res.ok()) {
      throw new Error(`Failed to list pending self-enrollments: ${res.status()}`);
    }
    const body = await res.json();
    await ctx.dispose();
    return body.items;
  }

  async rejectPendingSelfEnrollment(id: string): Promise<number> {
    const ctx = await this.ctx();
    const res = await ctx.post(`/api/pending-self-enrollments/${id}/reject`, { data: {} });
    const status = res.status();
    await ctx.dispose();
    return status;
  }

  async deleteAllPendingSelfEnrollments(): Promise<void> {
    const items = await this.getPendingSelfEnrollments();
    for (const item of items) {
      await this.rejectPendingSelfEnrollment(item.id);
    }
  }

  async waitForConfirmationToken(toEmail: string, timeoutMs = 10_000): Promise<string> {
    const deadline = Date.now() + timeoutMs;
    while (Date.now() < deadline) {
      const ctx = await request.newContext({ baseURL: PAPERCUT_BASE });
      const listRes = await ctx.get('/api/messages');
      const list = await listRes.json();

      for (const entry of list.messages ?? []) {
        const detailRes = await ctx.get(`/api/messages/${encodeURIComponent(entry.id)}`);
        const detail = await detailRes.json();
        const to = (detail.to ?? []).map((r: { address: string }) => r.address);
        if (to.includes(toEmail)) {
          const match = /token=([A-Za-z0-9_-]+)/.exec(detail.htmlBody ?? '');
          await ctx.dispose();
          if (match) return match[1];
        }
      }
      await ctx.dispose();
      await new Promise((resolve) => setTimeout(resolve, 300));
    }
    throw new Error(`No confirmation mail for ${toEmail} received within ${timeoutMs}ms`);
  }

  async waitForMailLink(toEmail: string, timeoutMs = 15_000): Promise<string> {
    const deadline = Date.now() + timeoutMs;
    while (Date.now() < deadline) {
      const ctx = await request.newContext({ baseURL: PAPERCUT_BASE });
      const list = await (await ctx.get('/api/messages')).json();

      for (const entry of list.messages ?? []) {
        const detail = await (
          await ctx.get(`/api/messages/${encodeURIComponent(entry.id)}`)
        ).json();
        const to = (detail.to ?? []).map((r: { address: string }) => r.address);
        const match = /href="([^"]+)"/.exec(detail.htmlBody ?? '');
        if (to.includes(toEmail) && match) {
          await ctx.dispose();
          const url = new URL(match[1].replace(/&amp;/g, '&'));
          return `${url.pathname}${url.search}`;
        }
      }
      await ctx.dispose();
      await new Promise((resolve) => setTimeout(resolve, 300));
    }
    throw new Error(`No mail with a link for ${toEmail} received within ${timeoutMs}ms`);
  }

  async deleteAllPapercutMessages(): Promise<void> {
    const ctx = await request.newContext({ baseURL: PAPERCUT_BASE });
    await ctx.delete('/api/messages');
    await ctx.dispose();
  }

  async getPapercutMessageCount(): Promise<number> {
    const ctx = await request.newContext({ baseURL: PAPERCUT_BASE });
    const res = await ctx.get('/api/messages');
    if (!res.ok()) {
      await ctx.dispose();
      throw new Error(`Failed to read Papercut messages: ${res.status()}`);
    }
    const body = await res.json();
    await ctx.dispose();
    return body.totalMessageCount ?? 0;
  }

  async getPapercutBccAddresses(): Promise<string[]> {
    const ctx = await request.newContext({ baseURL: PAPERCUT_BASE });
    const list = await (await ctx.get('/api/messages')).json();
    const addresses: string[] = [];
    for (const message of list.messages ?? []) {
      const detail = await (await ctx.get(`/api/messages/${message.id}`)).json();
      for (const recipient of detail.bCc ?? []) addresses.push(recipient.address);
    }
    await ctx.dispose();
    return addresses;
  }

  async waitForPapercutMessageCount(expected: number, timeoutMs = 10000): Promise<void> {
    const deadline = Date.now() + timeoutMs;
    let count = await this.getPapercutMessageCount();
    while (count !== expected && Date.now() < deadline) {
      await new Promise((resolve) => setTimeout(resolve, 250));
      count = await this.getPapercutMessageCount();
    }
    if (count !== expected) {
      throw new Error(`Expected ${expected} Papercut message(s), found ${count}`);
    }
  }

  async expectNoPapercutMessages(settleMs = 3000): Promise<void> {
    await new Promise((resolve) => setTimeout(resolve, settleMs));
    const count = await this.getPapercutMessageCount();
    if (count !== 0) {
      throw new Error(`Expected no Papercut messages, found ${count}`);
    }
  }

  async setSelfEnrollmentNotificationSetting(token: string, enabled: boolean): Promise<void> {
    await this.setUserSetting(token, 'SELF_ENROLLMENT_NOTIFICATION', enabled);
  }

  // ---------------------------------------------------------------
  // Calendar
  // ---------------------------------------------------------------

  async createCalendarEvent(
    token: string,
    payload: Partial<CalendarEventPayload> & { title: string; start: string; end: string },
  ): Promise<CalendarEvent> {
    const ctx = await this.userCtx(token);
    const res = await ctx.post('/api/calendar/events', {
      data: {
        description: '',
        allDay: false,
        locationName: '',
        locationAddress: '',
        locationUrl: '',
        visibility: CalendarEventVisibility.CLUB,
        categoryId: null,
        isPublic: false,
        recurrenceRule: null,
        reminderMinutesBefore: null,
        participants: [],
        ...payload,
      },
    });
    if (!res.ok()) {
      throw new Error(`Calendar event creation failed: ${res.status()} ${await res.text()}`);
    }
    const body = await res.json();
    await ctx.dispose();
    return body;
  }

  async deleteCalendarEvent(token: string, eventId: string): Promise<void> {
    const ctx = await this.userCtx(token);
    await ctx.delete(`/api/calendar/events/${eventId}`);
    await ctx.dispose();
  }

  async setPublicCalendar(enabled: boolean, title = 'Vereinskalender'): Promise<void> {
    const ctx = await this.ctx();
    const res = await ctx.put('/api/calendar/settings', {
      data: { publicCalendarEnabled: enabled, publicCalendarTitle: title, requireKey: false },
    });
    if (!res.ok()) {
      throw new Error(`Updating calendar settings failed: ${res.status()} ${await res.text()}`);
    }
    await ctx.dispose();
  }

  async payReceipt(
    token: string,
    receiptId: string,
    paymentMethod?: string,
    paymentDate?: string,
  ): Promise<void> {
    const ctx = await this.userCtx(token);
    const res = await ctx.post(`/api/receipts/${receiptId}/pay`, {
      data: { paymentMethod: paymentMethod ?? null, paymentDate: paymentDate ?? null },
    });
    if (!res.ok()) {
      throw new Error(`Marking receipt as paid failed: ${res.status()} ${await res.text()}`);
    }
    await ctx.dispose();
  }
}
