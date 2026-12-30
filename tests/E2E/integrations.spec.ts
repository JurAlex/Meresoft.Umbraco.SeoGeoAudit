import { expect, test } from './host';

test('Connect with Google opens the sign-in of the chosen provider and site', async ({ mount, page }) => {
    await page.route('**/seogeoaudit/settings', route => route.fulfill({ json: {
        enabled: true, thresholds: {}, scope: {}, schedule: { enabled: true, cron: '0 3 * * *' }, engine: {}, storage: {},
        integrations: { googleBusinessProfile: { enabled: true, clientId: 'client', clientSecret: '' } } } }));
    await page.route('**/integrations/sites', route => route.fulfill({ json: [
        { siteId: 1, domain: 'example.test' }, { siteId: 3, domain: 'other.test' }] }));
    await page.addInitScript(() => {
        (window as unknown as { opened: unknown[] }).opened = [];
        window.open = (...args) => { (window as unknown as { opened: unknown[] }).opened.push(args); return null; };
    });
    await mount('settings');
    const settings = page.locator('seogeoaudit-settings');
    await expect(settings.locator('input[name="integrations.googleBusinessProfile.clientSecret"]')).toHaveAttribute('type', 'password');
    const form = settings.locator('form').filter({ hasText: 'Test connection' });
    const connect = form.getByRole('button', { name: 'Connect with Google' });
    await form.locator('select[name=site]').selectOption('3');
    await form.locator('select[name=provider]').selectOption('googleBusinessProfile');
    await connect.click();
    await expect(form.getByText('Finish the sign-in in the new tab')).toBeVisible();
    await form.locator('select[name=provider]').selectOption('googleSearchConsole');
    await connect.click();
    await form.locator('select[name=provider]').selectOption('pageSpeedInsights');
    await connect.click();
    await expect(form.getByText('PageSpeed Insights uses an API key.')).toBeVisible();
    const root = '/umbraco/backoffice/seogeoaudit/';
    expect(await page.evaluate(() => (window as unknown as { opened: unknown[] }).opened)).toEqual([
        [root + 'business-profile/authorize?siteId=3', '_blank', 'noopener'], [root + 'gsc/authorize', '_blank', 'noopener']]);
});
