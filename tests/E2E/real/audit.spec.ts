import { test, expect, type Page } from '@playwright/test';

const runs = '/umbraco/management/api/v1/seogeoaudit/runs';

async function login(page: Page, variable: string) {
    const email = variable.includes('@') ? variable : process.env[variable];
    const password = process.env.SEOGEO_TEST_PASSWORD;
    if (!email || !password) throw new Error('Missing temporary backoffice credentials');
    await page.goto('/umbraco/');
    await page.locator('input[name=username]').fill(email);
    await page.locator('input[name=password]').fill(password);
    const current = page.waitForResponse(r => r.url().endsWith('/management/api/v1/user/current') && r.ok());
    await page.getByRole('button', { name: 'Login', exact: true }).click();
    const authorization = await (await current).request().headerValue('authorization');
    if (!authorization) throw new Error('Backoffice did not authorize the current user');
    return { authorization };
}

test('Administrator opens the section and audits two sites in both languages', async ({ page }) => {
    expect((await page.request.get(runs)).status()).toBe(401);
    const headers = await login(page, 'SEOGEO_TEST_ADMIN');
    await page.locator('a[href$="section/seogeoaudit"]').first().click();
    await expect(page.getByRole('button', { name: 'Run audit' })).toBeVisible({ timeout: 15000 });
    const response = await page.request.post(runs, { headers, data: { full: true, onlyChecks: ['onpage.title.exists'] } });
    expect(response.status()).toBe(202);
    const { runId } = await response.json();
    const path = runs + '/' + runId;
    await expect.poll(async () => (await (await page.request.get(path, { headers })).json()).status,
        { timeout: 30000 }).toBe('Completed');
    const report = await (await page.request.get(path, { headers })).json();
    expect(report).toMatchObject({ scoreVersion: 4, healthScore: 100, hasScore: true, coverage: 100, skippedChecks: 0, errorChecks: 0 });
    const legacy = '12345678-0000-0000-0000-000000000001';
    const history = await (await page.request.get(runs, { headers })).json();
    const previous = history.items.find((row: { id: string }) => row.id === legacy);
    if (previous) {
        expect(previous).toMatchObject({ scoreVersion: 1, healthScore: 100, metrics: null });
        const diff = await page.request.get(path + '/diff/' + legacy, { headers });
        expect(await diff.json()).toMatchObject({ fromScoreVersion: 1, toScoreVersion: 4, differentScoreVersions: true });
    }
    const { items }: { items: {documentId: number, siteId: number, culture: string, pageUrl: string, status: string}[] } =
        await (await page.request.get(path + '/results', { headers })).json();
    expect(items).toHaveLength(6);
    expect(new Set(items.map(i => i.siteId)).size).toBe(2);
    expect(new Set(items.map(i => i.documentId)).size).toBe(3);
    expect(new Set(items.map(i => i.culture))).toEqual(new Set(['en-US', 'fr-FR']));
    expect(new Set(items.map(i => i.pageUrl)).size).toBe(6);
    expect(items.every(i => i.status === 'Passed')).toBeTruthy();
    expect((await page.request.get(path + '/export?format=csv', { headers })).status()).toBe(200);
    await page.reload();
    const dashboard = page.locator('seogeoaudit-dashboard');
    await expect(dashboard.getByText('6 / 6', { exact: true })).toBeVisible({ timeout: 15000 });
    await expect(dashboard.getByRole('heading', { name: /^Health trend/ })).toHaveCount(3);
    await expect(dashboard.locator('fieldset').getByRole('combobox')).toHaveCount(1);
    const id = items[0].siteId;
    const count = items.filter(i => i.siteId === id).length;
    await dashboard.locator('fieldset').getByRole('combobox').selectOption(String(id));
    await expect(dashboard.getByText(count + ' / ' + count, { exact: true })).toBeVisible();
    await expect(dashboard.getByRole('heading', { name: /^Health trend/ })).toHaveCount(1);
    await expect(dashboard.getByRole('heading', { name: /^Health trend/ })).toContainText(String(id));
    await dashboard.getByRole('checkbox', {name:'OnPage'}).uncheck();
    await expect(dashboard.getByText(count + ' / ' + count, { exact: true })).toHaveCount(0);
    await dashboard.getByRole('checkbox', {name:'OnPage'}).check();
    await expect(dashboard.getByText(count + ' / ' + count, { exact: true })).toBeVisible();
    const refreshed = page.waitForResponse(r => r.url().includes('/seogeoaudit/dashboard?') && r.ok());
    await dashboard.getByRole('button', { name:'Refresh' }).click();
    await refreshed;
    const health = await page.request.get(runs.replace('/runs', '/health'), {headers});
    expect(await health.json()).toMatchObject({ checks: { database:'Ready', settings:'Valid', registries:'Consistent' } });
});

test('The browser can open the Google sign-in pages', async ({ page }) => {
    const open = async (path = 'gsc/authorize') => {
        const tab = await page.context().newPage();
        const answer = tab.waitForResponse(r => r.url().endsWith(path));
        // A browser reports an answer without a body as a failed navigation.
        await tab.goto('/umbraco/backoffice/seogeoaudit/' + path).catch(() => {});
        const status = (await answer).status();
        await tab.close();
        return status;
    };
    expect(await open()).toBe(401);
    await login(page, 'SEOGEO_TEST_ADMIN');
    // 400 is the answer of the page itself: the fixture has no OAuth client.
    expect(await open()).toBe(400);
    expect(await open('business-profile/authorize?siteId=1')).toBe(400);
});

test('Authenticated editor cannot read or start a site report', async ({ page }) => {
    const headers = await login(page, 'SEOGEO_TEST_EDITOR');
    expect((await page.request.get(runs.replace('/runs', '/health'), { headers })).status()).toBe(403);
    expect((await page.request.get(runs.replace('/runs', '/analytics/1'), { headers })).status()).toBe(403);
    expect((await page.request.get(runs, { headers })).status()).toBe(403);
    expect((await page.request.post(runs, { headers, data: { full: true } })).status()).toBe(403);
});

test('Reviewer with the section and one start node works with that site only', async ({ page }) => {
    const headers = await login(page, 'reviewer@example.test');
    const scope = await (await page.request.get(runs + '/scope', { headers })).json();
    expect(scope.all).toBe(false);
    expect(scope.sites).toHaveLength(1);
    const siteId = scope.sites[0].id;
    const data = { full: true, siteId, onlyChecks: ['onpage.title.exists'] };
    expect((await page.request.post(runs, { headers, data: { ...data, siteId: undefined } })).status()).toBe(403);
    const response = await page.request.post(runs, { headers, data });
    expect(response.status()).toBe(202);
    const path = runs + '/' + (await response.json()).runId;
    await expect.poll(async () => (await (await page.request.get(path, { headers })).json()).status, { timeout: 30000 }).toBe('Completed');
    // The earlier report covers both sites, so only the own one is listed.
    const history = await (await page.request.get(runs, { headers })).json();
    expect(history.items.every((run: { siteId: number }) => run.siteId === siteId)).toBeTruthy();
    expect((await page.request.get(path + '/export?format=csv', { headers })).status()).toBe(200);
    expect((await page.request.get(runs.replace('/runs', '/settings'), { headers })).status()).toBe(403);
    await page.locator('a[href$="section/seogeoaudit"]').first().click();
    await expect(page.locator('seogeoaudit-dashboard').getByText('4 / 4', { exact: true })).toBeVisible({ timeout: 15000 });
});

test('Umbraco loads each audit view once from its published ES module', async ({ page }) => {
    const prefix = '/App_Plugins/SeoGeoAudit/';
    const modules = ['dashboard', 'analytics', 'history', 'settings', 'document-widget'].map(name => prefix + name + '.element.js');
    const loaded: string[] = [];
    const errors: string[] = [];
    page.on('response', response => {
        const path = new URL(response.url()).pathname;
        if (!path.startsWith(prefix)) return;
        if (response.ok() && response.headers()['content-type']?.includes('javascript')) loaded.push(path);
        else errors.push(path + ' HTTP ' + response.status());
    });
    page.on('requestfailed', request => {
        if (request.url().includes(prefix)) errors.push(new URL(request.url()).pathname);
    });
    page.on('pageerror', error => errors.push(error.message));
    await login(page, 'SEOGEO_TEST_ADMIN');
    const documents = page.locator('a[href*="workspace/document/edit/"]');
    await expect(documents).toHaveCount(2);
    const section = page.locator('a[href$="section/seogeoaudit"]');
    await expect(section).toHaveCount(1);
    await section.click();

    for (const [tab, heading] of [['Dashboard', 'SEO & GEO audit'], ['Integrations Analytics', 'Integrations Analytics'], ['History', 'Audit history'], ['Settings', 'Audit settings']]) {
        const link = page.getByRole('tab', { name: tab, exact: true }).and(page.locator('a[href*="/seogeoaudit/view/"]'));
        await expect(link).toHaveCount(1);
        await link.click();
        await expect(page.getByRole('heading', { name: heading, exact: true })).toBeVisible();
    }
    await expect(page.locator('seogeoaudit-settings').getByRole('button', { name: 'Save', exact: true })).toBeVisible();
    await page.locator('a[href$="section/content"]').first().click();
    await documents.first().click();
    const widget = page.getByRole('tab', { name: 'SEO GEO Audit', exact: true }).and(page.locator('a[href$="/view/seo-geo-widget"]'));
    await expect(widget).toHaveCount(1);
    await widget.click();
    await expect(page.getByRole('heading', { name: 'Page health' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Audit this page' })).toBeEnabled();
    expect(errors).toEqual([]);
    expect(loaded.sort()).toEqual(modules.sort());
});

test('History supports keyboard inspection and returns focus on Escape', async ({ page }) => {
    await login(page, 'SEOGEO_TEST_ADMIN');
    await page.locator('a[href$="section/seogeoaudit"]').first().click();
    await expect(page.getByRole('checkbox', { name: 'Performance' })).toBeVisible({ timeout: 15000 });
    await expect(page.getByRole('checkbox', { name: 'GEO', exact: true })).not.toBeChecked();
    await page.locator('a[href$="/seogeoaudit/view/history"]').click();
    const open = page.getByRole('button', { name: /View details for/ }).first();
    await open.focus();
    await page.keyboard.press('Enter');
    const dialog = page.getByRole('dialog', { name: 'Audit details' });
    await expect(dialog).toBeVisible();
    await expect(dialog.getByRole('button', { name: 'Close' })).toBeFocused();
    // The next control exists only after the report has loaded.
    await expect(dialog.getByRole('button', { name: 'CSV' })).toBeVisible();
    await page.keyboard.press('Tab');
    await expect(dialog.getByRole('button', { name: 'CSV' })).toBeFocused();
    await dialog.getByRole('button',{name:'All findings'}).click();
    // The audit of titles has passed, so it has no findings.
    await dialog.getByLabel('Check status').selectOption('All');
    await dialog.getByLabel('Check category').selectOption('OnPage');
    await expect(dialog.getByText('Loading results…')).toHaveCount(0);
    await expect(dialog.getByText('Open document').first()).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();
    await expect(open).toBeFocused();
    await page.locator('a[href$="/seogeoaudit/view/settings"]').click();
    await expect(page.getByText('SEO field mappings', { exact: true })).toBeVisible();
});

test('Ignored findings and custom profiles work on a real database', async ({ page }) => {
    const headers = await login(page, 'SEOGEO_TEST_ADMIN');
    const root = runs.replace('/runs', '');
    const audit = async () => {
        const started = await page.request.post(runs, { headers, data: { full: true, onlyChecks: ['content.thin'] } });
        expect(started.status()).toBe(202);
        const path = runs + '/' + (await started.json()).runId;
        await expect.poll(async () => (await (await page.request.get(path, { headers })).json()).status, { timeout: 30000 }).toBe('Completed');
        return (await (await page.request.get(path + '/results?sort=url', { headers })).json()).items as
            { id: string; auditRunId: string; status: string; severity: string; message: string; profile: string; documentId: number }[];
    };
    const before = await audit();
    const failed = before.find(r => r.status === 'Failed')!;
    expect(failed).toMatchObject({ severity: 'Warning', ignoreScopes: ['Page', 'DocumentType', 'Site'] });
    const rule = { runId: failed.auditRunId, resultId: failed.id, scope: 'Page', reason: 'Short by design' };
    const past = await page.request.post(root + '/ignored', { headers, data: { ...rule, until: '2020-01-01' } });
    expect(past.status()).toBe(400);
    expect(await past.text()).toContain('The end date must not be in the past.');
    expect((await page.request.post(root + '/ignored', { headers, data: rule })).status()).toBe(201);

    const profile = root + '/settings/profiles/definitions/default';
    expect((await page.request.put(profile, { headers, data: { severities: { 'content.thin': 'Info' } } })).status()).toBe(204);
    const after = await audit();
    const own = after.filter(r => r.documentId === failed.documentId);
    expect(own.every(r => r.status === 'NotApplicable' && r.message.includes('Short by design'))).toBeTruthy();
    expect(after.some(r => r.status === 'Failed')).toBeTruthy();
    expect(after.every(r => r.severity === 'Info' && r.profile === 'default')).toBeTruthy();

    await page.locator('a[href$="section/seogeoaudit"]').first().click();
    const list = page.locator('seogeoaudit-dashboard .ignored');
    await list.locator('summary').click({ timeout: 15000 });
    await expect(list.locator('li')).toContainText('Short by design');
    await list.getByRole('button', { name: /Stop ignoring/ }).click();
    await expect(list.locator('li')).toHaveCount(0);
    expect((await page.request.delete(profile, { headers })).status()).toBe(204);
});

test('A complete audit reads the links between real pages', async ({ page }) => {
    const headers = await login(page, 'SEOGEO_TEST_ADMIN');
    const started = await page.request.post(runs, { headers, data: { full: true, includePerformance: true, includeGeo: true } });
    expect(started.status()).toBe(202);
    const path = runs + '/' + (await started.json()).runId;
    await expect.poll(async () => (await (await page.request.get(path, { headers })).json()).status, { timeout: 120000 }).toBe('Completed');
    const rows: { checkId: string; status: string; message: string; pageUrl: string }[] = [];
    for (let number = 1; rows.length === (number - 1) * 200; number++)
        rows.push(...(await (await page.request.get(`${path}/results?pageSize=200&page=${number}`, { headers })).json()).items);
    expect(rows.filter(r => r.status === 'Error').map(r => `${r.checkId} ${r.message}`)).toEqual([]);
    const only = (id: string) => rows.filter(r => r.checkId === id && r.status === 'Failed');
    expect(rows.find(r => r.checkId === 'tech.http.soft-404')!.status).toBe('Passed');
    // Only the French home page of the first site links to its child.
    expect(only('tech.links.orphans')).toHaveLength(1);
    expect(only('tech.links.orphans')[0].message).toContain('/alpha-en/about');
    expect(only('tech.links.inbound')[0].message).toContain('/alpha-fr/about-francais');
    expect(only('tech.links.depth')).toHaveLength(0);
    // Umbraco opens both forms, and the template has no canonical link.
    expect(only('tech.url.trailing-slash')).toHaveLength(1);
});
