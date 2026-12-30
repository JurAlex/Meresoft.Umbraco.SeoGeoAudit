import { api, expect, test } from './host';

test('Run audit displays a report matching the completed run', async ({ mount, page }) => {
    await mount('dashboard');
    await expect(page.getByText('No completed audits yet.')).toBeVisible();
    const started = page.waitForResponse(r => r.url().endsWith(api + '/runs') && r.request().method() === 'POST');
    await page.getByRole('button', { name: 'Run audit' }).click();
    const response = await started;
    expect(response.status()).toBe(202);
    const { runId } = await response.json();
    await expect(page.getByRole('heading', { name: 'Health score' })).toBeVisible({ timeout: 15000 });
    const details = await page.request.get(new URL(api + '/runs/' + runId, page.url()).href,
        { headers: { Authorization: 'Bearer integration' } });
    expect(details.ok()).toBeTruthy();
    const run = await details.json();
    expect(run.status).toBe('Completed');
    const results = await page.request.get(new URL(api + '/runs/' + runId + '/results', page.url()).href,
        { headers: { Authorization: 'Bearer integration' } });
    expect(results.ok()).toBeTruthy();
    const skipped = await page.request.get(new URL(api + '/runs/' + runId + '/results?status=NotApplicable', page.url()).href,
        { headers: { Authorization: 'Bearer integration' } });
    expect(run.totalChecks).toBe((await results.json()).total - (await skipped.json()).total);
    expect(run.totalChecks).toBeGreaterThan(0);
    await expect(page.getByRole('img', { name: run.healthScore + '% health', exact: true })).toBeVisible();
    await expect(page.getByText(run.passedChecks + ' / ' + run.totalChecks, { exact: true })).toBeVisible();
    await expect(page.getByText(run.failedChecks + ' failed', { exact: true })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Top 10 problems' })).toBeVisible();
});

test('An empty audit has no health score', async ({ mount, page }) => {
    await mount('dashboard');
    const headers = { Authorization: 'Bearer integration' };
    const runs = new URL(api + '/runs', page.url()).href;
    const response = await page.request.post(runs, { headers, data: { full: true, onlyChecks: [] } });
    expect(response.status()).toBe(202);
    const { runId } = await response.json();
    await expect.poll(async () => (await (await page.request.get(runs + '/' + runId, { headers })).json()).status)
        .toBe('Completed');
    await mount('dashboard');
    await expect(page.getByText('No data', { exact: true }).first()).toBeVisible();
    await expect(page.getByText('v4 · Coverage 0%', { exact: true })).toBeVisible();
    await expect(page.getByRole('img', { name: '0% health' })).toHaveCount(0);
});
