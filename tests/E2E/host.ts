import { test as base, expect } from '@playwright/test';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { existsSync } from 'node:fs';
import { createInterface } from 'node:readline';
import { build } from 'esbuild';

export { expect };
export const api = '/umbraco/management/api/v1/seogeoaudit';

// Only the Umbraco shell is substituted. Bundle the actual Lit components and HTTP client.
async function bundle(component: string) {
    const result = await build({
        entryPoints: [`src/Meresoft.Umbraco.SeoGeoAudit/Backoffice/Client/${component}.element.ts`],
        bundle: true, write: false, target: 'es2022', format: 'iife',
        plugins: [{
            name: 'test-backoffice',
            setup(builder) {
                builder.onResolve({ filter: /^@umbraco-cms\/backoffice\// }, () =>
                    ({ path: 'shell', namespace: 'test' }));
                builder.onLoad({ filter: /shell/, namespace: 'test' }, () => ({
                    resolveDir: process.cwd(),
                    contents: `
                        import { LitElement } from 'lit';
                        export { css, html, svg, nothing } from 'lit';
                        export { keyed } from 'lit/directives/keyed.js';
                        export { customElement, property, state } from 'lit/decorators.js';
                        export const umbLocalizationManager = { registerLocalization() {} };
                        export const UMB_AUTH_CONTEXT = Symbol(), UMB_DOCUMENT_WORKSPACE_CONTEXT = Symbol(),
                            UMB_VARIANT_CONTEXT = Symbol();
                        export class UmbLitElement extends LitElement {
                            consumeContext() {}
                            getContext(key) {
                                if (key === UMB_AUTH_CONTEXT) return { getLatestToken: async () => 'integration' };
                            }
                        }`,
                }));
            },
        }],
    });
    return result.outputFiles[0].text;
}

type Mount = (component: 'history' | 'analytics' | 'dashboard' | 'document-widget' | 'settings') => Promise<void>;
export const test = base.extend<{ mount: Mount }>({
    channel: existsSync('/Applications/Google Chrome.app/Contents/MacOS/Google Chrome') ? 'chrome' : undefined,
    mount: async ({ page }, use) => {
        const dll = 'tests/Integration/bin/Debug/net10.0/Meresoft.Umbraco.SeoGeoAudit.Integration.dll';
        const server = spawn('dotnet', [dll, '--e2e'], { stdio: ['pipe', 'pipe', 'inherit'] });
        const exited = once(server, 'exit');
        const lines = createInterface({ input: server.stdout });
        try {
            let origin = '';
            for await (const line of lines) {
                if (line.startsWith('AUDIT_URL=')) {
                    origin = line.slice('AUDIT_URL='.length);
                    break;
                }
            }
            if (!origin) throw new Error('Test server did not start. Run dotnet test tests/Integration first.');
            await use(async component => {
                await page.goto(origin);
                await page.addScriptTag({ content: await bundle(component) });
                await page.evaluate(name => {
                    const view = document.createElement('seogeoaudit-' + name);
                    if (name === 'document-widget') {
                        view.setAttribute('document-id', '1');
                        view.setAttribute('culture', 'en-US');
                    }
                    document.body.append(view);
                }, component);
            });
        } finally {
            lines.close();
            server.stdin.end();
            const timer = setTimeout(() => server.kill(), 5000);
            try { await exited; } finally { clearTimeout(timer); }
        }
    },
});
