import { locale, t, num } from './localization.js';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { UMB_AUTH_CONTEXT } from '@umbraco-cms/backoffice/auth';
import { css, customElement, html, svg, nothing } from '@umbraco-cms/backoffice/external/lit';
import { AuditApi, localDate } from './audit-api.js';

type Site = { id: number; name: string };
type Snapshot<T> = { at: string; pageUrl: string; error: boolean; data?: T } | null;
type Metrics = { clicks: number; impressions: number; ctr: number; position: number };
type Search = Metrics & { startDate: string; endDate: string; days: (Metrics & { date: string })[] };
type Profile = { site: Record<string,string>; profile: Record<string,string>; differences: string[] };
type Device = { hasErrors: boolean; lcp?: number; inp?: number; cls?: number; fcp?: number; ttfb?: number };
type Report = {
    search: Snapshot<Search>; profile: Snapshot<Profile>;
    performance?: { at: string; total: number; items: { pageUrl: string; culture: string; error: boolean;
        metrics?: { mobile: Device; desktop: Device } }[] };
};

function link(value: string) {
    try {
        const url = new URL(value);
        if (['http:', 'https:'].includes(url.protocol) && !url.username && !url.password)
            return html`<a href=${url.href} target="_blank" rel="noopener noreferrer">${value}</a>`;
    } catch { /* Invalid sources remain plain text. */ }
    return value;
}

function snapshot<T>(row: Snapshot<T>, render: (data: T) => unknown) {
    return html`${row ? html`<small>${localDate(row.at)} · ${row.pageUrl}</small>` : nothing}
        ${row?.error ? html`<p class="error">${t('Measurement error')}</p>` :
            row?.data ? render(row.data) : html`<p>${t('No data')}</p>`}`;
}

function search(data: Search) {
    const labels = { clicks: t('Clicks'), impressions: t('Impressions'), ctr: 'CTR', position: t('Average position') };
    const keys = Object.keys(labels) as (keyof Metrics)[];
    const format = (key: keyof Metrics, value: number) => value == null ? '—' :
        key === 'ctr' ? num(100 * value,2) + '%' : value.toLocaleString(locale, { maximumFractionDigits: 2 });
    return html`<p>${data.startDate} – ${data.endDate}</p><div class="grid">${keys.map(key => {
        const values = data.days.map(day => day[key]);
        const max = Math.max(...values) || 1;
        const points = values.map((v,i) => [2 + 196*i/Math.max(1,values.length-1), 46 - 42*v/max].join(',')).join(' ');
        return html`<article>${labels[key]}<strong>${format(key,data[key])}</strong>
            ${values.length > 1 ? svg`<svg viewBox="0 0 200 50" aria-hidden="true">
            <polyline stroke="currentColor" stroke-width="2" fill="none" points=${points}/></svg>` : nothing}</article>`;
    })}</div><details><summary>${t('Daily measurements')}</summary><table>
        <tr><th>${t('Date')}</th>${keys.map(k => html`<th>${labels[k]}</th>`)}</tr>
        ${data.days.map(day => html`<tr><td>${day.date}</td>${keys.map(k => html`<td>${format(k,day[k])}</td>`)}</tr>`)}
    </table></details>`;
}


@customElement('seogeoaudit-analytics')
export default class AnalyticsElement extends UmbLitElement {
    private api = new AuditApi(async () => (await this.getContext(UMB_AUTH_CONTEXT))?.getLatestToken() ?? '');
    private request?: AbortController;
    private sites: Site[] = [];
    private site?: number;
    private report?: Report;
    private page = 1;
    private error = '';

    connectedCallback() { super.connectedCallback(); void this.load(); }
    disconnectedCallback() { this.request?.abort(); super.disconnectedCallback(); }

    private async load(page = 1) {
        this.request?.abort();
        const { signal } = this.request = new AbortController();
        this.error = '';
        this.report = undefined;
        this.requestUpdate();
        try {
            if (!this.site) {
                const { sites } = await this.api.request<{ sites: Site[] }>('/runs/scope', signal);
                if (signal.aborted) return;
                this.sites = sites;
                this.site = sites[0]?.id;
            }
            if (!this.site) throw new Error(t('No accessible sites.'));
            const report = await this.api.request<Report>('/analytics/' + this.site + '?page=' + page, signal);
            if (signal.aborted) return;
            this.page = page;
            this.report = report;
        } catch (e) {
            if (!signal.aborted) this.error = e instanceof Error ? e.message : t('Could not load analytics.');
        } finally { this.requestUpdate(); }
    }

    private performance(data: Report['performance']) {
        if (!data) return html`<p>${t('No data')}</p>`;
        return html`<small>${localDate(data.at)} · ${data.total} ${t('pages')}</small>
            <table><tr><th>${t('Page')}</th><th>${t('Device')}</th><th>${t('LCP (s)')}</th><th>${t('INP (ms)')}</th><th>CLS</th><th>${t('FCP (s)')}</th><th>${t('TTFB (s)')}</th></tr>
            ${data.items.map(item => (['mobile','desktop'] as const).map(device => {
                const m = item.metrics?.[device];
                return html`<tr><td>${link(item.pageUrl)} · ${item.culture}</td><td>${t(device)}</td>
                    ${!m || m.hasErrors ? html`<td colspan="5">${item.error || m?.hasErrors ? t('Measurement error') : t('No data')}</td>` :
                    [m.lcp,m.inp,m.cls,m.fcp,m.ttfb].map(n => html`<td>${n == null ? '—' : num(n)}</td>`)}</tr>`;
            }))}</table>
            ${data.total > 20 ? html`<button ?disabled=${this.page === 1} @click=${() => this.load(this.page-1)}>${t('Previous')}</button>
                ${t('Page')} ${this.page} ${t('of')} ${Math.ceil(data.total/20)}
                <button ?disabled=${this.page*20 >= data.total} @click=${() => this.load(this.page+1)}>${t('Next')}</button>` : nothing}`;
    }

    private panels(r: Report) {
        return html`<section><h2>Google Search Console</h2>${snapshot(r.search, search)}</section>
            <section><h2>PageSpeed Insights</h2>${this.performance(r.performance)}</section>
            <section><h2>Google Business Profile</h2>${snapshot(r.profile, p => html`
                <table><tr><th>${t('Field')}</th><th>${t('Website')}</th><th>Google</th><th>${t('Comparison')}</th></tr>
                ${['name','phone','address'].map(k => html`<tr><th>${t(k[0].toUpperCase()+k.slice(1))}</th><td>${p.site[k] || '—'}</td>
                    <td>${p.profile[k] || '—'}</td><td>${p.differences.includes(k) ? t('Mismatch') : t('Match')}</td></tr>`)}</table>`)}</section>`;
    }

    render() {
        return html`<h1>${t('Integrations Analytics')}</h1>
            <p>${t('Latest completed audits. Enable integrations in Settings and run the relevant checks from Dashboard to collect data.')}</p>
            ${this.sites.length > 1 ? html`<label>${t('Site')} <select @change=${(e: Event) => { this.site = Number((e.target as HTMLSelectElement).value); void this.load(); }}>
                ${this.sites.map(s => html`<option value=${s.id} ?selected=${s.id === this.site}>${s.name}</option>`)}</select></label>` : this.sites[0]?.name}
            <button @click=${() => this.load()}>${t('Refresh')}</button>
            ${this.error ? html`<p role="alert">${this.error}</p>` : this.report ? this.panels(this.report) : html`<p role="status">${t('Loading…')}</p>`}`;
    }

    static styles = css`
        :host{overflow-wrap:anywhere}button,select{max-width:100%;white-space:normal}header,footer{flex-wrap:wrap}
        :host {display:block;padding:24px;color:var(--uui-color-text,#233451);overflow-wrap:anywhere}
        section {background:var(--uui-color-surface,white);border-radius:8px;margin-top:18px;padding:20px;overflow:auto}
        h2,h3 {margin:0 0 12px} h2 {font-size:18px}
        button,select {font:inherit;padding:8px 14px;border:1px solid #8794a5;border-radius:4px;margin:4px;cursor:pointer}
        button {background:#294467;color:white} button:disabled {opacity:.55}
        .grid {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(185px,100%),1fr));gap:12px}
        article {padding:16px;border:1px solid #bbc6d3;border-radius:6px;min-width:0}
        strong {display:block;font-size:24px;margin-top:8px;font-variant-numeric:tabular-nums}
        svg {color:#088477;width:100%} details {padding:12px 0} summary {cursor:pointer}
        table {width:100%;border-collapse:collapse;margin:12px 0;min-width:550px}
        td,th {text-align:left;padding:10px;border-bottom:1px solid #cdd7de}
        a {color:inherit} .error,[role=alert] {color:#b23128}
    `;
}
