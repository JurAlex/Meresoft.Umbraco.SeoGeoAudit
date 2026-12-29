import { api, expect, test } from './host';

const detail = 'SEO GEO Audit is off because it requires SQL Server and this site uses another database. The site itself is not affected.';

for (const component of ['dashboard', 'settings', 'document-widget'] as const)
    test('An unsupported database is explained in ' + component, async ({ mount, page }) => {
        await page.route('**' + api + '/**', route => route.fulfill({
            status: 503, contentType: 'application/problem+json', json: { status: 503, title: 'Unsupported database', detail }
        }));
        await mount(component);
        await expect(page.getByText(detail).first()).toBeVisible();
        await expect(page.getByText('Select at least one category.')).toHaveCount(0);
    });
