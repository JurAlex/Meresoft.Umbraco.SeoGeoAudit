import { expect, test } from './host';

const score = { healthScore: 40, hasScore: true, coverage: 100 };

test('A finding is ignored from the document widget with a reason', async ({ mount, page }) => {
    const row = (id: string, ignoreScopes: string[]) => ({ id, auditRunId: 'run', checkId: 'content.thin', category: 'Content', severity: 'Warning',
        status: 'Failed', priority: 'P2', resolutionTarget: 'Developer', message: id, ignoreScopes });
    await page.route('**/seogeoaudit/page/1?*', route => route.fulfill({ json: {
        ...score, history: [], results: [row('page-row', ['Page', 'DocumentType', 'Site']), row('installation-row', [])] } }));
    const sent: object[] = [];
    await page.route('**/seogeoaudit/ignored', route => {
        sent.push(route.request().postDataJSON());
        return sent.length === 1 ? route.fulfill({ status: 400, contentType: 'text/plain', body: 'The end date must not be in the past.' })
            : route.fulfill({ status: 201, json: { id: 'rule' } });
    });
    await mount('document-widget');
    const view = page.locator('seogeoaudit-document-widget');
    for (const summary of await view.locator('article summary').all()) await summary.click();
    await expect(view.getByRole('button', { name: 'Ignore this finding' })).toHaveCount(1);
    await view.getByRole('button', { name: 'Ignore this finding' }).click();
    await view.getByRole('button', { name: 'Ignore', exact: true }).click();
    expect(sent).toHaveLength(0);
    await view.getByLabel('Ignore for').selectOption('DocumentType');
    await view.getByLabel('Reason').fill('Short by design');
    await view.getByRole('button', { name: 'Ignore', exact: true }).click();
    await expect(view.getByRole('alert')).toHaveText('The end date must not be in the past.');
    await expect(view.getByLabel('Reason')).toHaveValue('Short by design');
    await view.getByRole('button', { name: 'Ignore', exact: true }).click();
    await expect(view.getByText('Ignored from the next audit. This report stays as it is.')).toBeVisible();
    expect(sent[1]).toEqual({ runId: 'run', resultId: 'page-row', scope: 'DocumentType', reason: 'Short by design', until: null });
});

test('The dashboard lists ignored findings and stops ignoring them', async ({ mount, page }) => {
    await page.route('**/seogeoaudit/dashboard?*', route => route.fulfill({ json: {
        items: [{ ...score, id: 'example', status: 'Completed', startedAtUtc: '2026-12-29T12:00:00Z', scoreVersion: 3,
            passedChecks: 9, totalChecks: 9, failedChecks: 0, errorChecks: 0, skippedChecks: 0 }], problems: [], pages: [], sites: [], pageCount: 1 } }));
    await page.route('**/runs/example/problems?*', route => route.fulfill({ json: { items: [] } }));
    const rule = { id: 'one', siteId: 1, checkId: 'content.thin', documentType: null, documentId: 2, documentKey: 'key', documentName: 'Contacts',
        reason: '<img src=x>', createdBy: 'Editor', createdAtUtc: '2026-12-29T12:00:00Z', expiresAtUtc: '2026-12-30T00:00:00Z', expired: true, canRemove: true };
    await page.route('**/seogeoaudit/ignored', route => route.fulfill({ json: [rule,
        { ...rule, id: 'two', documentId: null, documentType: 'landing', expiresAtUtc: null, expired: false, canRemove: false }] }));
    let removed = '';
    await page.route('**/seogeoaudit/ignored/*', route => { removed = route.request().method() + route.request().url().split('/').pop(); return route.fulfill({ status: 204 }); });
    await mount('dashboard');
    const list = page.locator('seogeoaudit-dashboard .ignored');
    await list.locator('summary').click();
    await expect(list.locator('summary')).toHaveText('Ignored findings · 2');
    await expect(list.getByRole('link', { name: 'Contacts' })).toHaveAttribute('href', /edit\/key$/);
    await expect(list.locator('li').first()).toContainText('<img src=x>');
    await expect(list.locator('li').first()).toContainText('expired');
    await expect(list.locator('li').last()).toContainText('document type landing');
    // The second rule belongs to another owner as well.
    await expect(list.getByRole('button', { name: /Stop ignoring/ })).toHaveCount(1);
    await list.getByRole('button', { name: /Stop ignoring/ }).click();
    await expect(list.locator('li')).toHaveCount(1);
    expect(removed).toBe('DELETEone');
});

test('Settings create, change and remove a profile', async ({ mount, page }) => {
    await page.route('**/seogeoaudit/settings', route => route.fulfill({ json: {
        enabled: true, thresholds: {}, scope: {}, schedule: { enabled: true, cron: '0 3 * * *' }, engine: {}, storage: {}, integrations: {} } }));
    await page.route('**/integrations/sites', route => route.fulfill({ json: [] }));
    await page.route('**/settings/fields', route => route.fulfill({ json: { types: {}, mappings: {} } }));
    const profiles = [{ name: 'default', exclude: [] as string[], thresholds: {}, severities: {}, source: 'Supplied', removable: false }];
    await page.route('**/settings/profiles', route => route.fulfill({ json: { types: ['landing'], file: {}, saved: {}, profiles,
        checks: [{ id: 'content.thin', severity: 'Warning' }, { id: 'content.faq.block', severity: 'Info' }], thresholds: { MinContentWords: 300 } } }));
    let sent: unknown;
    let inUse = true;
    await page.route('**/settings/profiles/definitions/promo', route => {
        if (route.request().method() === 'PUT') {
            sent = route.request().postDataJSON();
            profiles.push({ name: 'promo', ...route.request().postDataJSON(), source: 'Settings', removable: true });
        } else if (inUse) return route.fulfill({ status: 409, json: 'The profile is assigned to landing.' });
        else profiles.pop();
        return route.fulfill({ status: 204 });
    });
    await mount('settings');
    const form = page.locator('seogeoaudit-settings form').filter({ hasText: 'Edit profiles' });
    await form.getByLabel('Name', { exact: true }).fill('promo');
    await form.getByText('Limits · 0').click();
    await form.getByLabel('Min Content Words').fill('120');
    await form.getByText('Checks · 0 changed').click();
    await form.getByLabel('Content length').selectOption('Info');
    await form.getByLabel('Frequently asked questions').selectOption('-');
    await form.getByRole('button', { name: 'Create profile' }).click();
    await expect(form.getByText('Profile saved. It applies to the next audit.')).toBeVisible();
    expect(sent).toEqual({ exclude: ['content.faq.block'], thresholds: { MinContentWords: 120 }, severities: { 'content.thin': 'Info' } });
    await expect(form.getByLabel('Profile to edit')).toHaveValue('promo');
    await expect(form.getByLabel('Content length')).toHaveValue('Info');
    await expect(form.getByText('Checks · 2 changed')).toBeVisible();
    await expect(page.locator('seogeoaudit-settings form').filter({ hasText: 'Save profile' }).getByLabel('Profile').locator('option')).toHaveCount(3);

    await form.getByRole('button', { name: 'Delete profile' }).click();
    await expect(form.getByRole('alert')).toHaveText('The profile is assigned to landing.');
    inUse = false;
    await form.getByRole('button', { name: 'Delete profile' }).click();
    await expect(form.getByText('Profile deleted.')).toBeVisible();
    await expect(form.getByLabel('Profile to edit').locator('option')).toHaveCount(2);
});
