import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test } from './host';
import english from '../../src/Meresoft.Umbraco.SeoGeoAudit/Backoffice/Client/en-US';

test('English resources cover the registry and preserve template arguments', () => {
    const root = 'src/Meresoft.Umbraco.SeoGeoAudit/Checks';
    const ids = new Set<string>();
    for (const folder of readdirSync(root, { withFileTypes: true }).filter(f => f.isDirectory())) {
        for (const file of readdirSync(join(root, folder.name)).filter(f => f.endsWith('Check.cs'))) {
            const source = readFileSync(join(root, folder.name, file), 'utf8');
            const id = source.match(/string Id => "([^"]+)"/)![1];
            ids.add(id);
            for (const field of ['Title', 'Description', 'Recommendation']) {
                const expected = source.match(new RegExp('string ' + field + ' => (".*");'))![1];
                expect(english[id + '.' + field as keyof typeof english]).toBe(JSON.parse(expected));
            }
        }
    }
    expect(ids.size).toBe(107);
    for (const [key, value] of Object.entries(english)) {
        expect(value.trim()).not.toBe('');
        expect(value.match(/\{\d+\}/g)).toEqual(key.match(/\{\d+\}/g));
    }
});

test.use({ locale: 'fr-FR', timezoneId: 'UTC' });
test('English labels and values remain readable in another browser locale', async ({ mount, page }) => {
    await page.setViewportSize({ width: 390, height: 850 });
    await page.route('**/seogeoaudit/dashboard?*', route => route.fulfill({ json: {
        items: [{ id:'example',startedAtUtc:'2026-03-15T12:00:00Z', hasScore:true, healthScore:81.25,
            scoreVersion:2,coverage:95.75,passedChecks:13,totalChecks:16,failedChecks:3 }],
        problems:[], pages:[], sites:[]
    }}));
    await mount('dashboard');
    const view = page.locator('seogeoaudit-dashboard');
    await expect(view.getByRole('img', {name:'81.25% health'})).toBeVisible();
    await expect(view.getByText('v2 · Coverage 95.75%')).toBeVisible();
    await expect(view.getByText(/Last completed · 3\/15\/2026/)).toBeVisible();
    expect(await view.locator('button,legend,h2').evaluateAll(nodes =>
        nodes.every(n => n.scrollWidth <= n.clientWidth + 1))).toBeTruthy();
});
