import { api, expect, test } from './host';

test('Analytics isolates sites, ignores retired provider data', async ({ mount, page }) => {
    await page.route('**' + api + '/runs/scope', r => r.fulfill({ json: { sites: [{id:1,name:'A'}, {id:2,name:'B'}] } }));
    const at = '2026-12-01T10:00:00Z';
    const day = { clicks: 4, impressions: 25, ctr: .16, position: 2 };
    await page.route('**' + api + '/analytics/**', r => r.request().url().includes('/analytics/2?')
        ? r.fulfill({status:403}) : r.fulfill({ json: {
            search: { at, data: { ...day, days: [day,day] } },
            profile: { at, data: { site: {name:'ABC'}, profile:{name:'XYZ'}, differences:['name'] } },
            performance: { at, total:1, items:[{pageUrl:'https://example.test', metrics:{mobile:{lcp:2.33},desktop:{hasErrors:true}}}] },
            openAI: { at, data: { answers: [
                {prompt:'Source?',response:'<img src=x>',citations:['javascript:alert(1)','https://example.test/a'],cited:true},
                {prompt:'Other',citations:[],cited:false}, {prompt:'Unavailable',hasError:true,citations:[]}
            ] } }, budget: { month:'2026-12',spent:3,limit:8,remaining:5,requests:12 }
        }}));
    await mount('analytics');
    const view = page.locator('seogeoaudit-analytics');
    for (const text of ['16.00%', '2.33', 'Measurement error', 'Mismatch'])
        await expect(view.getByText(text).first()).toBeVisible();
    await expect(view.getByText(/Source\?|AI Budget|OpenAI/)).toHaveCount(0);
    await view.getByRole('combobox').selectOption('2');
    await expect(view.getByRole('alert')).toContainText('permission');
    await expect(view.getByText('Source?')).toHaveCount(0);
});
