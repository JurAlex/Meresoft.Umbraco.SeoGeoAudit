import { defineConfig } from '@playwright/test';
import { existsSync } from 'node:fs';

const baseURL = process.env.SEOGEO_TEST_URL;
if (baseURL !== 'http://127.0.0.1:51874') throw new Error('Expected the running PO_site preview');
export default defineConfig({
    testDir: '.', testMatch: 'latest-site-audit.spec.ts', timeout: 150000, workers: 1,
    expect: { timeout: 15000 },
    use: { baseURL, channel: existsSync('/Applications/Google Chrome.app/Contents/MacOS/Google Chrome') ? 'chrome' : undefined,
        trace: 'off', screenshot: 'off', video: 'off' }
});
