import { expect, test } from './host';

test('Findings are read-only and preserve robots.txt', async ({ mount, page }) => {
    await mount('document-widget');
    const audit = page.getByRole('button', { name: 'Audit this page' });
    const issue = page.getByRole('article').filter({ hasText: 'tech.robots.sitemap-link' });
    const robots = async () => (await page.request.get(new URL('/robots.txt', page.url()).href)).text();
    const original = await robots();
    await audit.click();
    await expect(issue).toBeVisible();
    await issue.locator('summary').click();
    await expect(issue.getByText(/Recommendation/)).toBeVisible();
    await expect(page.getByRole('button', { name: /^(Fix|Confirm|Rollback)$/ })).toHaveCount(0);
    expect(await robots()).toBe(original);
});
