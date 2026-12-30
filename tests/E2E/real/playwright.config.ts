import { defineConfig } from '@playwright/test';
import { existsSync } from 'node:fs';
import { resolve } from 'node:path';

const baseURL = process.env.SEOGEO_TEST_URL || 'http://127.0.0.1:51873';
if (!process.env.SEOGEO_TEST_SQLSERVER) throw new Error('Missing SEOGEO_TEST_SQLSERVER');
if (new URL(baseURL).hostname !== '127.0.0.1') throw new Error('Expected local test server');
if (baseURL.endsWith(':51874') && process.env.SEOGEO_REAL_RUNNING !== '1') throw Error('The local site must already be running');
export default defineConfig({
    testDir: '.', workers: 1, timeout: 150000, retries: 0,
    testMatch: baseURL === 'http://127.0.0.1:51874' ? 'latest-site-audit.spec.ts' : 'audit.spec.ts',
    expect: { timeout: 15000 },
    use: {
        baseURL, channel: existsSync('/Applications/Google Chrome.app/Contents/MacOS/Google Chrome') ? 'chrome' : undefined,
        trace: 'off', screenshot: 'off', video: 'off'
    },
    webServer: process.env.SEOGEO_REAL_RUNNING === '1' ? undefined : {
        cwd: resolve(__dirname, '../../..'),
        command: 'bash tests/UmbracoHost/start.sh',
        url: baseURL + '/__fixture/ready',
        timeout: 240000, reuseExistingServer: false,
        gracefulShutdown: { signal: 'SIGTERM', timeout: 30000 }
    }
});
