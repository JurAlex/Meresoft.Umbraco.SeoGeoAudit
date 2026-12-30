import { expect, test } from './host';

const supplied = (name: string) => ({ name, exclude: [] as string[], thresholds: {}, severities: {}, source: 'Supplied', removable: false });
const score = { healthScore: 30, hasScore: true, coverage: 100 };

test('A closed site shows the reason next to its limited score', async ({ mount, page }) => {
    await page.route('**/seogeoaudit/dashboard?*', route => route.fulfill({ json: {
        items: [{ ...score, id: 'example', status: 'Completed', startedAtUtc: '2026-12-29T12:00:00Z', scoreVersion: 3,
            passedChecks: 9, totalChecks: 12, failedChecks: 3, skippedChecks: 0, errorChecks: 0, priorityCounts: [0,1,0,0,2],
            metrics: { capped: true, blockers: [{ siteId: 1, reason: 'RobotsDisallowAll', cap: 30 }], seo: score, geo: score, categories: {} } }],
        problems: [], pages: [], sites: [], pageCount: 3
    }}));
    const row = (target: string) => ({ id: target, auditRunId: 'example', checkId: 'onpage.title.length', category: 'OnPage',
        severity: 'Recommendation', status: 'Failed', priority: 'R', message: 'Title length 9', pageUrl: 'https://example.test/', durationMs: 1 });
    await page.route('**/runs/example/problems?*', route => route.fulfill({ json: { items: [] } }));
    await page.route('**/runs/example/results?*', route => {
        const target = new URL(route.request().url()).searchParams.get('target');
        const items = target === 'Recommendation' ? [row(target)] : [];
        return route.fulfill({ json: { items, total: items.length, page: 1, pageSize: 20 } });
    });
    await mount('dashboard');
    const view = page.locator('seogeoaudit-dashboard');
    await expect(view.getByRole('alert')).toContainText('robots.txt blocks the whole site. Score limited to 30%.');
    await expect(view.getByText('v3 · Coverage 100%')).toBeVisible();
    await expect(view.getByRole('button', { name: 'Recommendation · 2' })).toBeVisible();
    await view.getByRole('button', { name: 'All findings' }).click();
    await expect(view.locator('[data-group=Recommendation]')).toContainText('Title length 9');
    await expect(view.locator('[data-group=Developer]')).not.toContainText('Title length 9');
});

test('Settings assign a profile to a document type', async ({ mount, page }) => {
    await page.route('**/seogeoaudit/settings', route => route.fulfill({ json: {
        enabled: true, thresholds: {}, scope: {}, schedule: { enabled: true, cron: '0 3 * * *' }, engine: {}, storage: {}, integrations: {}
    }}));
    await page.route('**/integrations/sites', route => route.fulfill({ json: [] }));
    await page.route('**/settings/fields', route => route.fulfill({ json: { types: {}, mappings: {} } }));
    const saved: Record<string,string> = {};
    let request = '';
    await page.route('**/settings/profiles*', route => {
        if (route.request().method() === 'PUT') {
            request = new URL(route.request().url()).search;
            return route.fulfill({ status: 204 });
        }
        return route.fulfill({ json: { types: ['article', 'contactPage'], file: { article: 'article' }, saved, profiles: [
            supplied('default'), supplied('article'), { ...supplied('contact'), exclude: ['content.thin'] }], checks: [], thresholds: {} } });
    });
    await mount('settings');
    const form = page.locator('seogeoaudit-settings form').filter({ hasText: 'Audit profiles' });
    await expect(form.getByLabel('Profile')).toHaveValue('');
    await expect(form.getByText('From configuration · article')).toBeAttached();
    await form.getByLabel('Document type').selectOption('contactPage');
    await expect(form.getByText('From configuration · default')).toBeAttached();
    await form.getByLabel('Profile').selectOption('contact');
    await form.getByRole('button', { name: 'Save profile' }).click();
    await expect(form.getByText('Profile saved. It applies to the next audit.')).toBeVisible();
    expect(request).toBe('?type=contactPage&profile=contact');
    await expect(form.getByText('Checks that do not apply · 1')).toBeVisible();
});

test('The document widget names the applied profile', async ({ mount, page }) => {
    await page.route('**/seogeoaudit/page/1?*', route => route.fulfill({ json: {
        ...score, profile: 'contact', history: [], results: [{ id: 'a', auditRunId: 'r', checkId: 'umbraco.media.unused', category: 'Umbraco',
            severity: 'Recommendation', status: 'Failed', priority: 'R', diagnostic: true, resolutionTarget: 'Developer', message: '40% unused' }]
    }}));
    await mount('document-widget');
    const view = page.locator('seogeoaudit-document-widget');
    await expect(view.getByText('Coverage 100% · Profile contact')).toBeVisible();
    await expect(view.locator('[data-group=Recommendation]')).toContainText('CMS diagnostic');
});

test('The document widget shows page results before the sitemap checks finish', async ({ mount, page }) => {
    const row = (id: string, checkId: string) => ({ id, auditRunId: 'r', checkId, category: 'OnPage', severity: 'Warning',
        status: 'Failed', priority: 'P2', resolutionTarget: 'Developer', message: checkId });
    const early = row('a', 'onpage.h1.exists'), late = row('b', 'onpage.title.unique');
    let finished = false, started = '';
    await page.route('**/seogeoaudit/page/1?*', route => {
        const request = route.request(), url = new URL(request.url());
        if (request.method() === 'POST') { started = url.search; return route.fulfill({ status: 202, json: { runId: 'r' } }); }
        if (!url.searchParams.get('runId') || !started) return route.fulfill({ json: { healthScore: 0, hasScore: false, coverage: 0, history: [], results: [], status: null, runningRunId: null } });
        return route.fulfill({ json: finished
            ? { ...score, healthScore: 64, status: 'Completed', history: [{ id: 'r', startedAtUtc: '2026-12-29T12:00:00Z' }], results: [early, late] }
            : { healthScore: 0, hasScore: false, coverage: 0, status: 'Running', history: [], results: [early] } });
    });
    await mount('document-widget');
    const view = page.locator('seogeoaudit-document-widget');
    await view.getByRole('button', { name: 'Audit this page' }).click();
    const findings = view.locator('[data-group=Developer]');
    await expect(findings).toContainText('onpage.h1.exists');
    expect(new URLSearchParams(started).get('background')).toBe('true');
    await expect(view.getByRole('status')).toContainText('The score appears when they finish.');
    await expect(view.getByText('No data')).toHaveCount(0);
    await expect(view.getByText('Coverage')).toHaveCount(0);
    finished = true;
    await expect(findings).toContainText('onpage.title.unique', { timeout: 10000 });
    await expect(view.getByLabel('Health score')).toContainText('64');
    await expect(view.getByRole('status')).toHaveCount(0);
    await expect(view.getByLabel('Page history')).toHaveValue('r');
});

test('A reopened document widget follows the audit that is still running', async ({ mount, page }) => {
    await page.route('**/seogeoaudit/page/1?*', route => route.fulfill({ json: new URL(route.request().url()).searchParams.get('runId')
        ? { healthScore: 0, hasScore: false, coverage: 0, status: 'Cancelled', history: [], results: [] }
        : { ...score, status: 'Completed', runningRunId: 'r', history: [], results: [] } }));
    await mount('document-widget');
    await expect(page.locator('seogeoaudit-document-widget').getByRole('alert')).toContainText('Audit cancelled. Partial results retained.');
});

test('A page audit shows its progress and can be cancelled', async ({ mount, page }) => {
    const early = { id: 'a', auditRunId: 'r', checkId: 'onpage.h1.exists', category: 'OnPage', severity: 'Warning',
        status: 'Failed', priority: 'P2', resolutionTarget: 'Developer', message: 'No H1' };
    const empty = { healthScore: 0, hasScore: false, coverage: 0, history: [], results: [], status: null, runningRunId: null, progress: null };
    let processed = 76, cancelled = false, reject = true;
    await page.route('**/seogeoaudit/runs/r/cancel', route => {
        if (reject) { reject = false; return route.fulfill({ status: 500 }); }
        cancelled = true;
        return route.fulfill({ json: { status: 'Running', canCancel: false } });
    });
    await page.route('**/seogeoaudit/page/1?*', route => {
        if (route.request().method() === 'POST') return route.fulfill({ status: 202, json: { runId: 'r' } });
        const run = new URL(route.request().url()).searchParams.get('runId');
        const history = [{ id: 'old', startedAtUtc: '2026-12-28T12:00:00Z' }];
        if (!run) return route.fulfill({ json: empty });
        if (run === 'old') return route.fulfill({ json: { ...score, healthScore: 64, status: 'Completed', history, results: [{ ...early, auditRunId: 'old' }] } });
        return route.fulfill({ json: { ...empty, history, results: [early], status: cancelled ? 'Cancelled' : 'Running',
            progress: cancelled ? null : { processed, planned: 89, canCancel: true } } });
    });
    await mount('document-widget');
    const view = page.locator('seogeoaudit-document-widget');
    const start = view.getByRole('button', { name: 'Audit this page' });
    await start.click();
    const bar = view.getByRole('progressbar', { name: 'Audit progress' });
    await expect(bar).toHaveAttribute('value', '76');
    await expect(bar).toHaveAttribute('max', '89');
    await expect(view.getByText('76 of 89 checks done')).toBeVisible();
    await expect(start).toBeDisabled();
    processed = 80;
    await expect(view.getByText('80 of 89 checks done')).toBeVisible({ timeout: 10000 });

    const stop = view.getByRole('button', { name: 'Cancel audit' });
    await stop.click();
    await expect(view.getByRole('alert')).toContainText('HTTP 500');
    await expect(stop).toBeEnabled();
    await stop.click();
    await expect(view.getByRole('button', { name: 'Cancelling…' })).toBeDisabled();
    await expect(view.getByRole('alert')).toContainText('Audit cancelled. Partial results retained.', { timeout: 10000 });
    await expect(bar).toHaveCount(0);
    await expect(view.locator('[data-group=Developer]')).toContainText('onpage.h1.exists');
    await expect(view.getByText('Coverage')).toHaveCount(0);
    await expect(start).toBeEnabled();
    // The earlier report stays reachable: it must not look selected while the cancelled audit is shown.
    const history = view.getByLabel('Page history');
    await expect(history.locator('option:checked')).toHaveText('Unfinished audit');
    await history.selectOption('old');
    await expect(view.getByLabel('Health score')).toContainText('64');
    await expect(history.locator('option')).toHaveCount(1);
});

test('An incomplete crawl warns without claiming a score cap', async ({ mount, page }) => {
    await page.route('**/seogeoaudit/dashboard?*', route => route.fulfill({ json: {
        items: [{ ...score, healthScore: 100, id: 'example', status: 'Completed', startedAtUtc: '2026-12-29T12:00:00Z',
            scoreVersion: 4, passedChecks: 1, totalChecks: 1, failedChecks: 0, skippedChecks: 0, errorChecks: 0,
            priorityCounts: [0,0,0,0,0], metrics: { capped: false, blockers: [{ siteId: 1, reason: 'NoindexEverywhere',
                possible: true, evidenceGap: 'Page limit reached', cap: 30 }], seo: score, geo: score, categories: {} } }],
        problems: [], pages: [], sites: [], pageCount: 1
    }}));
    await mount('dashboard');
    const warning = page.locator('.limits');
    await expect(warning).toContainText('Possible blocker');
    await expect(warning).toContainText('Page limit reached');
    await expect(warning).not.toContainText('limited to');
});

for (const admin of [true, false]) {
    test('Shared Search Console settings respect administrator access: ' + admin, async ({ mount, page }) => {
        await page.route('**/seogeoaudit/settings', route => route.fulfill({ json: {
            enabled: true, thresholds: {}, scope: {}, schedule: { enabled: true, cron: '0 3 * * *' },
            engine: {}, storage: {}, canManageSearchConsole: admin,
            integrations: { googleSearchConsole: { clientId: 'shared-id' } }
        }}));
        await page.route('**/integrations/sites', route => route.fulfill({ json: [] }));
        await mount('settings');
        const view = page.locator('seogeoaudit-settings');
        await expect(view.getByText('Integrations', { exact: true })).toBeVisible();
        await expect(view.locator('input').filter({ visible: true }).first()).toBeVisible();
        expect(await view.locator('input').evaluateAll(nodes =>
            nodes.some(node => (node as HTMLInputElement).value === 'shared-id'))).toBe(admin);
    });
}

test('Quick and Complete display separate document histories', async ({ mount, page }) => {
    await page.route('**/seogeoaudit/page/1?*', route => {
        const mode = new URL(route.request().url()).searchParams.get('mode');
        return route.fulfill({ json: { ...score, mode, healthScore: mode === 'Quick' ? 77 : 91,
            history: [{ id: mode, startedAtUtc: '2026-12-29T12:00:00Z' }], results: [] } });
    });
    await mount('document-widget');
    const view = page.locator('seogeoaudit-document-widget');
    await expect(view.getByLabel('Page history')).toHaveValue('Complete');
    await view.getByLabel('Audit mode').selectOption('Quick');
    await expect(view.getByLabel('Page history')).toHaveValue('Quick');
    await expect(view.getByLabel('Health score')).toContainText('77');
});

test('A profile copy preserves rules and can reset the draft', async ({ mount, page }) => {
    await page.route('**/seogeoaudit/settings', r => r.fulfill({ json: {
        enabled: true, thresholds: {}, scope: {}, schedule: { enabled: true, cron: '0 3 * * *' }, engine: {}, storage: {}, integrations: {}
    }}));
    await page.route('**/integrations/sites', r => r.fulfill({ json: [] }));
    await page.route('**/settings/fields', r => r.fulfill({ json: { types: {}, mappings: {} } }));
    const data = { types: ['post'], file: {}, saved: {}, thresholds: { minContentWords: '300' },
        checks: [{ id: 'content.thin', severity: 'Warning' }], profiles: [
            { name: 'default', exclude: [], source: 'Supplied', thresholds: {}, severities: {} }, { name: 'contact', exclude: ['content.thin'], source: 'Supplied', thresholds: {}, severities: {} }] };
    await page.route('**/settings/profiles', r => r.fulfill({ json: data }));
    let body;
    await page.route('**/settings/profiles/definitions/mycopy', r => {
        body = r.request().postDataJSON();
        data.profiles.push({ name: 'mycopy', source: 'Settings', removable: true, ...body });
        return r.fulfill({ status: 204 });
    });
    await mount('settings');
    const view = page.locator('seogeoaudit-settings');
    await view.getByLabel('Profile to edit').selectOption('contact');
    const rule = view.locator('select[name="check:content.thin"]');
    await expect(rule).toHaveValue('-');
    await view.locator('summary').filter({ hasText: 'Checks' }).click();
    await view.locator('summary').filter({ hasText: 'Limits' }).click();
    await rule.selectOption('Recommendation');
    await view.getByLabel('Save a copy as').fill('mycopy');
    await view.getByPlaceholder('300').fill('150');
    await view.getByText('Save changes').click();
    await expect(view.getByText('Delete profile')).toBeVisible();
    expect(body).toEqual({ exclude: [], thresholds: { minContentWords: 150 }, severities: { 'content.thin': 'Recommendation' } });
    await view.getByText('Reset draft').click();
    await expect(rule).toHaveValue('');
    await expect(view.getByLabel('Profile to edit')).toHaveValue('');
});

test('A confirmed editable field opens the audited variant', async ({ mount, page }) => {
    const key = 'b87ca810-4544-4527-8cb9-78d3c848bfa1';
    await page.route('**/seogeoaudit/page/1?*', route => route.fulfill({ json: {
        ...score, history: [], results: [{ id: 'a', auditRunId: 'r', checkId: 'content.thin', category: 'Content',
            severity: 'Warning', status: 'Failed', priority: 'P2', documentKey: key, culture: 'en-US',
            editorVariant: 'en-US', editorField: 'body', resolutionTarget: 'Umbraco', message: 'Short text' }]
    }}));
    await mount('document-widget');
    const view = page.locator('seogeoaudit-document-widget');
    const link = view.getByRole('link', { name: 'Open field · body', includeHidden: true });
    await expect(link).toHaveAttribute('href', '/umbraco/section/content/workspace/document/edit/' + key + '/en-US/view/content');

    await link.evaluate(element => {
        element.addEventListener('click', event => {
            event.preventDefault();
            history.pushState({}, '', (element as HTMLAnchorElement).pathname);
            const workspace = document.createElement('div');
            document.body.append(workspace);
            const field = document.createElement('div');
            field.dataset.mark = 'property:body';
            field.textContent = 'Editable body';
            field.scrollIntoView = () => field.dataset.located = 'true';
            workspace.attachShadow({ mode: 'open' }).append(field);
        });
    });
    await link.dispatchEvent('click');
    await expect(page.getByText('Editable body')).toHaveAttribute('data-located', 'true');
});
