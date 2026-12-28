import { build } from 'esbuild';
import { readFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { join } from 'node:path';

const project = fileURLToPath(new URL('../src/Meresoft.Umbraco.SeoGeoAudit/', import.meta.url));
const manifest = JSON.parse(await readFile(join(project, 'Backoffice/manifest.json'), 'utf8'));
const elements = manifest.extensions.filter(e => e.element).map(e => e.element);
const output = '/App_Plugins/SeoGeoAudit/';
if (elements.length !== 5 || new Set(elements).size !== 5 ||
    elements.some(path => !path.startsWith(output) || !/^[a-z-]+\.element\.js$/.test(path.slice(output.length)))) {
    throw new Error('Expected five distinct SeoGeoAudit ES modules in manifest.json');
}
await build({
    entryPoints: elements.map(path => join(project, 'Backoffice/Client', path.slice(output.length, -3) + '.ts')),
    outdir: join(project, 'wwwroot', output),
    bundle: true, format: 'esm', target: 'es2022',
    external: ['@umbraco-cms/backoffice/*'], logLevel: 'info',
});
