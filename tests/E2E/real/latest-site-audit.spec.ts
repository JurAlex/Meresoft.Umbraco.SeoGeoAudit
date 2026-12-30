import { test, expect } from '@playwright/test';
import type { ResultDto } from '../../../src/Meresoft.Umbraco.SeoGeoAudit/Backoffice/Client/audit-api';

test('@T33c @T33d @T33e @T33f @T33g Latest site audit matches History and survives a document audit', async ({page}) => {
    const email = process.env.SEOGEO_TEST_ADMIN;
    const password = process.env.SEOGEO_TEST_PASSWORD;
    if (!email || !password) throw Error('Missing local credentials');
    const mutations: string[] = [];
    page.on('request', request => {
        if (request.url().includes('/seogeoaudit/fix/')) mutations.push(request.method());
    });
    const files = async () => Promise.all(['/robots.txt','/llms.txt'].map(async path => {
        const response = await page.request.get(path);
        return [response.status(), await response.text()];
    }));
    const before = await files();
    await page.goto('/umbraco/');
    await page.locator('input[name=username]').fill(email);
    await page.locator('input[name=password]').fill(password);
    const current = page.waitForResponse(r => r.url().endsWith('/management/api/v1/user/current') && r.ok());
    await page.getByRole('button', { name: 'Login', exact: true }).click();
    const authorization = await (await current).request().headerValue('authorization');
    if (!authorization) throw Error('Missing authorization');
    const headers = {authorization};
    const runs = '/umbraco/management/api/v1/seogeoaudit/runs';
    await page.locator('a[href$="section/seogeoaudit"]').first().click();
    const dash = page.locator('seogeoaudit-dashboard');
    const latest = dash.locator('.latest');
    const start = page.waitForResponse(r => r.url().endsWith(runs) && r.request().method() === 'POST');
    await dash.getByRole('button',{name:'Run audit'}).click();
    const {runId} = await (await start).json();
    await expect(latest).toHaveAttribute('data-run', runId, {timeout: 90000});
    const dashboardUrl = page.url();
    const path = runs + '/' + runId;
    const run = await (await page.request.get(path,{headers})).json();
    expect(run.status).toBe('Completed');
    expect(run.scoreVersion).toBe(4);
    const exported = await (await page.request.get(path + '/export?format=json', { headers })).json();
    expect(exported.scoreVersion).toBe(4);
    expect(exported.metrics.Overall.HealthScore).toBe(run.healthScore);
    expect(exported.metrics.Overall.Failed).toBe(run.failedChecks);
    await expect(latest).toContainText(run.failedChecks + ' failed · ' + run.errorChecks + ' errors');
    // The report opens by problem. The same findings are listed one by one in the other view.
    await expect(latest).toContainText((run.failedChecks + run.errorChecks) + ' findings');
    await latest.getByRole('button',{name:'All findings'}).click();
    await expect(latest).toContainText((run.failedChecks + run.errorChecks) + ' matching results');
    const results = async (query:string) => (await page.request.get(path + '/results?' + query,{headers})).json();
    for (const [label,ext] of [['CSV','csv'],['JSON','json'],['Markdown','md']]) {
        const file = page.waitForEvent('download');
        await latest.getByRole('button',{name:label,exact:true}).click();
        const download = await file;
        expect(download.suggestedFilename()).toBe('audit-' + runId + '.' + ext);
        expect(await download.failure()).toBeNull();
    }
    await latest.getByRole('combobox',{name:'Sort by'}).selectOption('url');
    await latest.getByRole('button',{name:/Ascending/}).click();
    const sorted = await results('target=Developer&sort=url&descending=true&pageSize=20');
    const ids = latest.locator('[data-group="Developer"] details');
    await expect.poll(() => ids.evaluateAll(nodes => nodes.map(n => n.getAttribute('data-result'))))
        .toEqual(sorted.items.map((row:ResultDto) => row.id));
    await latest.getByRole('button',{name:/Descending/}).click();
    await latest.getByRole('combobox',{name:'Sort by'}).selectOption('priority');
    await expect(latest).toContainText((run.failedChecks + run.errorChecks) + ' matching results');
    const charts = dash.locator('.issue-trends').first();
    await expect(charts.locator('svg')).toHaveCount(3);
    await expect(charts.locator('.priority-grid')).not.toContainText(' vs ');
    for (const [i,key] of ['P1','P2','P3'].entries()) {
        const labels = charts.locator('[data-priority=' + key + '] svg text');
        await expect(labels.last()).toHaveText(String(run.priorityCounts[i]));
        await expect(labels).toHaveCount(await charts.locator('tbody tr').count());
    }
    await charts.locator('summary').press('Enter');
    await expect(charts.locator('tbody tr').last().locator('td').first()).toHaveText(String(run.metrics.criticalCount));
    await charts.locator('[data-priority=P2] button').press('Enter');
    await expect(latest).toContainText(run.metrics.warningCount + ' matching results');
    await latest.getByText('Reset filters').click();
    await expect(latest).toContainText((run.failedChecks + run.errorChecks) + ' matching results');
    const sections = ['Umbraco','Developer','Error'];
    for (const name of sections) {
        const data = await results((name === 'Error' ? 'status=Error' : 'target=' + name) + '&pageSize=20');
        const group = latest.locator('[data-group="' + name + '"]');
        await expect(group.locator('h3')).toContainText('· ' + data.total);
        expect(await group.locator('details').evaluateAll(nodes => nodes.map(n => n.getAttribute('data-result'))))
            .toEqual(data.items.map((row:ResultDto) => row.id));
    }
    expect(run.metrics.criticalCount + run.metrics.warningCount + run.metrics.infoCount + run.metrics.recommendationCount).toBe(run.failedChecks);
    await latest.getByRole('button',{name:/P1 High/}).click();
    await expect(latest).toContainText(run.metrics.criticalCount + ' matching results');
    await latest.getByText('Reset filters').click();
    const developer = latest.locator('[data-group="Developer"]');
    await developer.getByText('Next results').click();
    await expect(developer).toContainText('Page 2 of');
    await dash.locator('li button.jump').first().click();
    await expect(latest.getByRole('combobox',{name:'Check',exact:true})).not.toHaveValue('');
    await latest.getByText('Reset filters').click();
    await latest.getByRole('searchbox',{name:'Page URL'}).fill('/no-such-page-33b');
    await expect(latest).toContainText('No matching results.');
    await latest.getByText('Reset filters').click();
    await latest.getByRole('combobox',{name:'Status',exact:true}).selectOption('Failed');
    await expect(latest).toContainText(run.failedChecks + ' matching results');
    const failed = await results('status=Failed&pageSize=20');
    const doc = failed.items.find((r:ResultDto) => r.documentKey);
    expect(doc).toBeTruthy();
    await page.locator('a[href$="/history"]').first().click();
    const history = page.locator('seogeoaudit-history');
    await history.getByRole('button',{name:/View details for/}).first().click();
    const modal = history.locator('dialog');
    await expect(modal).toContainText(runId);
    await modal.getByRole('button',{name:'All findings'}).click();
    await modal.getByRole('combobox',{name:'Check status'}).selectOption('Failed');
    await expect(modal).toContainText(run.failedChecks + ' matching results');
    await expect(modal.getByRole('button',{name:/P1 High/})).toContainText(String(run.metrics.criticalCount));
    for (const target of ['Developer','Umbraco']) {
        const part = await results('target=' + target + '&pageSize=20');
        const section = modal.locator('[data-group="' + target + '"]');
        await expect(section.locator('h3')).toContainText('· ' + part.total);
        expect(part.priorityCounts.reduce((a:number,b:number) => a+b,0)).toEqual(part.total);
        await expect.poll(() => section.locator('details').evaluateAll(nodes => nodes.map(n => n.getAttribute('data-result'))))
            .toEqual(part.items.map((r:ResultDto) => r.id));
    }
    await page.evaluate(() => {
        Object.defineProperty(navigator, 'clipboard', {value: {writeText: async (value:string) => {
            document.body.dataset.copiedTask = value;
        }}});
    });
    expect(await page.locator('body').getAttribute('data-copied-task')).toBeNull();
    await modal.getByRole('button',{name:'Copy task'}).first().click();
    const copied = await page.locator('body').getAttribute('data-copied-task');
    expect(copied).toContain('Verify:');
    expect(copied).not.toMatch(/https?:|@|[<>]|localhost|127\.0\.0\.1|token=|password/i);
    await page.goto(dashboardUrl);
    await latest.getByRole('button',{name:'All findings'}).click();
    const row = latest.locator('[data-result="' + doc.id + '"]');
    await row.locator('summary').first().press('Enter');
    await expect(row).toContainText('Recommendation');
    if (doc.resolutionTarget === 'Umbraco') {
        await expect(row).toContainText(doc.editorField);
        await expect(row).toContainText('Document #' + doc.documentId);
        await expect(row.getByRole('button',{name:'Copy task'})).toHaveCount(0);
    }
    await row.getByText('Open document').click();
    await page.locator('a[href$="/view/seo-geo-widget"]').first().click();
    const audited = page.waitForResponse(r => r.url().includes('/seogeoaudit/page/') && r.request().method() === 'POST');
    await page.getByRole('button',{name:'Audit this page'}).click();
    expect((await audited).ok()).toBeTruthy();
    const widget = page.locator('seogeoaudit-document-widget');
    await expect(widget.getByRole('button',{name:/P2 Medium/})).toBeVisible();
    await expect(widget.locator('article').first()).toBeVisible();
    await expect(widget.getByRole('button',{name:/^(Fix|Confirm|Rollback)$/})).toHaveCount(0);
    await expect(widget.locator('[data-group]')).toHaveCount(4);
    await expect(widget.getByText('Fix history')).toHaveCount(0);
    await expect(widget).toContainText('Profile ', { timeout: 30000 });
    const started = page.waitForResponse(r => r.url().includes('/seogeoaudit/page/') && r.request().method() === 'POST');
    await widget.getByRole('button', {name:'Audit this page'}).click();
    const pending = await (await started).json();
    const control = runs + '/' + pending.runId;
    const progress = await page.request.get(control + '/progress', {headers});
    expect(progress.ok()).toBeTruthy();
    const cancelled = await page.request.post(control + '/cancel', {headers});
    expect(cancelled.ok()).toBeTruthy();
    await expect(widget).toContainText('Audit cancelled', { timeout: 30000 });
    await page.goto(dashboardUrl);
    await page.reload();
    await expect(latest).toHaveAttribute('data-run',runId);
    await page.setViewportSize({width:540,height:850});
    await expect(latest.locator('[data-problem]').first()).toBeVisible();
    expect(await latest.evaluate(e => e.scrollWidth <= e.clientWidth + 1)).toBeTruthy();
    expect(mutations).toEqual([]);
    expect(await files()).toEqual(before);
    const retired = '/umbraco/management/api/v1/seogeoaudit/fix/';
    const unused = '00000000-0000-0000-0000-000000000000';
    for (const suffix of [unused, unused + '/rollback', 'options']) {
        const response = await page.request.post(retired + suffix, { headers, data: [] });
        expect([404,405]).toContain(response.status());
    }
    await page.locator('a[href$="/seogeoaudit/view/settings"]').click();
    await expect(page.getByText('SEO field mappings', {exact:true})).toBeVisible();
    await expect(page.getByText(/AutoFix|Fix Rollback Days/i)).toHaveCount(0);
    await expect(page.getByText(/AI Visibility|OpenAI|Perplexity|Monthly Budget/i)).toHaveCount(0);
    const settings = await (await page.request.get(runs.replace('/runs','/settings'), {headers})).json();
    expect(settings.integrations.aiVisibility).toBeUndefined();
    console.log('Site report',runId,run.totalChecks,run.failedChecks,run.errorChecks);
});
