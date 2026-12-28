import { umbLocalizationManager as manager } from '@umbraco-cms/backoffice/localization-api';
import { html, nothing } from '@umbraco-cms/backoffice/external/lit';
import english from './en-US.js';

export const locale = 'en-US';
const messages = Object.fromEntries(Object.entries(english).map(([key,text]) => ['seoGeoAudit_' + key, text]));
manager.registerLocalization({ $code: locale, $dir: 'ltr', ...messages });

export function num(value: number, digits = 0) {
    return value.toLocaleString(locale, { minimumFractionDigits: digits, maximumFractionDigits: Math.max(digits, 6) });
}

export function t(key: string, ...args: (string | number)[]) {
    const text = Object.hasOwn(english, key) ? english[key as keyof typeof english] : key;
    return text.replace(/\{(\d+)\}/g, (_, i) => String(args[Number(i)] ?? ''));
}

export function checkTitle(id: string) {
    return Object.hasOwn(english, id + '.Title') ? t(id + '.Title') : id;
}

export function finding(id: string, message?: string | null) {
    if (!Object.hasOwn(english, id + '.Title')) return html`<span>${message}</span>`;
    return html`<div><b>${checkTitle(id)}</b><p>${t(id + '.Description')}</p>
        <p>${t('Recommendation')} · ${t(id + '.Recommendation')}</p>
        ${message ? html`<details><summary>${t('Original report')}</summary>${message}</details>` : nothing}</div>`;
}
