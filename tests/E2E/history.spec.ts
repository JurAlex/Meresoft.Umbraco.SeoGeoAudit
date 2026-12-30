import { expect, test } from './host';

test('History separates confirmed changes from incomplete comparisons', async ({ mount, page }) => {
    const run = { id: 'later', startedAtUtc: '2026-12-29T12:00:00Z', trigger: 'Manual', status: 'Completed',
        scoreVersion: 3, coverage: 80, passedChecks: 8, failedChecks: 2, totalChecks: 10 };
    await page.route('**/seogeoaudit/runs/scope', r => r.fulfill({ json: { sites: [] } }));
    await page.route('**/seogeoaudit/runs?*', r => r.fulfill({ json: {
        items: [{ ...run, id: 'early' }, run], total: 2
    } }));
    await page.route('**/seogeoaudit/runs/later', r => r.fulfill({ json: run }));
    await page.route('**/seogeoaudit/runs/later/diff/early', r => r.fulfill({ json: {
        configurationWarning: 'Different', newIssues: 2, resolvedIssues: 3, persistentIssues: 4, unverified: 5,
        outOfScope: 6, withoutBaseline: 7, notApplicable: 8
    } }));
    await mount('history');
    await page.getByText('Use as baseline').first().click();
    await page.getByText('Details', { exact: true }).last().click();
    const modal = page.getByRole('dialog');
    await expect(modal).toContainText('Audit settings differ.');
    await expect(modal).toContainText('2 regressions · 3 resolved · 4 persistent');
    await expect(modal).toContainText('7 without baseline · 5 unverified · 8 no longer applicable · 6 out of scope');
});
