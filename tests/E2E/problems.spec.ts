import { expect, test } from './host';

const score = { healthScore: 40, hasScore: true, coverage: 100 };
const problem = (checkId: string, severity: string, count: number, cause: string | null, places: object[] = [], extra = {}) => ({
    checkId, category: 'OnPage', severity, status: 'Failed', priority: { Critical: 'P1', Warning: 'P2', Recommendation: 'R' }[severity],
    diagnostic: false, scope: 'Page', count, cause, placeCount: places.length, places, ...extra });

test('Problems are shown first and lead to the affected pages', async ({ mount, page }) => {
    await page.route('**/seogeoaudit/dashboard?*', route => route.fulfill({ json: {
        items: [{ ...score, id: 'example', status: 'Completed', startedAtUtc: '2026-12-29T12:00:00Z', scoreVersion: 3,
            passedChecks: 9, totalChecks: 70, failedChecks: 60, errorChecks: 1, skippedChecks: 0, priorityCounts: [35,24,0,1,1] }],
        problems: [], pages: [], sites: [], pageCount: 40
    }}));
    const queries: URLSearchParams[] = [];
    await page.route('**/runs/example/problems?*', route => {
        queries.push(new URL(route.request().url()).searchParams);
        return route.fulfill({ json: { items: [
            problem('onpage.images.alt-missing', 'Critical', 35, 'Template',
                [{ documentType: 'article', templateId: 10, template: 'Article page', affected: 35, checked: 36 }]),
            problem('onpage.lang.attribute', 'Warning', 24, 'Layout',
                [{ documentType: 'article', templateId: 10, template: 'Article page', affected: 12, checked: 12 },
                 { documentType: 'folder', templateId: 0, template: null, affected: 12, checked: 12 }]),
            problem('onpage.title.length', 'Recommendation', 1, 'Pages', []),
            problem('tech.robots.valid', 'Critical', 1, null, [], { status: 'Error', priority: null, scope: 'Domain' })
        ] } });
    });
    await page.route('**/runs/example/problems/groups?*', route => route.fulfill({ json: {
        items: [{ templateId: 10, template: 'Article page', pages: 35, occurrences: 47 }], total: 1, page: 1, pageSize: 20
    }}));
    const results: URLSearchParams[] = [];
    await page.route('**/runs/example/results?*', route => {
        const query = new URL(route.request().url()).searchParams;
        results.push(query);
        const row = { siteId: 1, documentId: 1, canIgnore: true, id: 'row-' + query.get('page'), auditRunId: 'example', checkId: 'onpage.images.alt-missing', category: 'OnPage',
            severity: 'Critical', status: 'Failed', priority: 'P1', resolutionTarget: 'Developer', pageUrl: 'https://example.test/news',
            message: 'Image missing alt: /a.png (and 59 more)', durationMs: 1,
            detailsJson: '{"violations":{"total":60,"complete":true,"items":[{"target":"javascript:alert(1)","note":null},{"target":"/b.png","note":"312 KB"}]}}' };
        return route.fulfill({ json: { items: [row], total: 35, page: Number(query.get('page')), pageSize: 20 } });
    });
    let ignored = false;
    await page.route('**/seogeoaudit/ignores**', route => {
        if (route.request().method() === 'POST') {
            ignored = !route.request().url().includes('restore');
            return route.fulfill({ json: {} });
        }
        return route.fulfill({ json: [{ active: ignored, rule: { id: 'decision', scope: 'page', documentId: 1,
            checkId: 'onpage.images.alt-missing', reason: 'Reviewed', author: 7, createdUtc: '2026-12-29T12:00:00Z' } }] });
    });
    await mount('dashboard');
    const view = page.locator('seogeoaudit-dashboard .latest');
    await expect(view.getByRole('button', { name: 'By problem' })).toHaveAttribute('aria-pressed', 'true');
    await expect(view.getByText('4 problems · 61 findings')).toBeVisible();
    expect(results).toHaveLength(0);
    await view.getByRole('button', { name: 'By template' }).click();
    await expect(view).toContainText('35 unique pages · 47 findings');
    await view.getByRole('button', { name: 'By problem' }).click();
    await expect(view.getByText('4 problems · 61 findings')).toBeVisible();

    const template = view.locator('[data-problem="onpage.images.alt-missing"]');
    await expect(template).toContainText('35 pages');
    await expect(template).toContainText('Likely cause: template Article page');
    await expect(view.locator('[data-problem="onpage.lang.attribute"]')).toContainText('Likely cause: shared layout');
    await expect(view.locator('[data-problem="tech.robots.valid"]')).toContainText('Check errors');

    await template.locator('summary').first().click();
    await expect(template).toContainText('article · Article page · 35 of 36 pages');
    const row = template.locator('[data-result=row-1]');
    await row.locator(':scope > summary').click();
    await expect(row.getByText('Affected elements · 60')).toBeVisible();
    await expect(row.getByText('/b.png · 312 KB')).toBeVisible();
    await expect(row.getByText('The first 2 are listed.')).toBeVisible();
    await expect(row.locator('a')).toHaveCount(0);
    await row.getByText('Manage exceptions').click();
    await row.getByLabel('Reason').fill('Reviewed');
    await row.getByText('Ignore in future audits').click();
    await expect(row).toContainText('Reviewed');
    await row.getByRole('button', { name: 'Restore' }).click();
    await expect(row.getByRole('button', { name: 'Restore' })).toHaveCount(0);
    expect(ignored).toBe(false);
    await template.getByRole('button', { name: 'Next pages' }).click();
    await expect(template.locator('[data-result=row-2]')).toBeVisible();
    await template.getByRole('button', { name: 'Show only these pages' }).click();
    await expect.poll(() => results.at(-1)?.get('documentType')).toBe('article');
    expect(Object.fromEntries(results.at(-1)!)).toMatchObject({ checkId: 'onpage.images.alt-missing', status: 'Failed',
        severity: 'Critical', templateId: '10', page: '1' });

    // Priorities narrow the problems without another request.
    const loaded = queries.length;
    await view.getByRole('button', { name: /^P2 Medium/ }).click();
    await expect(view.locator('[data-problem]')).toHaveCount(1);
    expect(queries).toHaveLength(loaded);
    await view.getByRole('button', { name: 'Reset filters' }).click();
    await expect(view.locator('[data-problem]')).toHaveCount(4);

    await view.getByRole('searchbox', { name: 'Page URL' }).fill('/news');
    await expect.poll(() => queries.at(-1)?.get('url')).toBe('/news');

    await view.getByRole('button', { name: 'All findings' }).click();
    await expect(view.locator('[data-group=Developer]')).toBeVisible();
    await expect(view.locator('[data-problem]')).toHaveCount(0);
});
