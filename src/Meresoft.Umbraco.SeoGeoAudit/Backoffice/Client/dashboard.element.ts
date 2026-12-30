import { priorities, label, limits } from './priorities.js';
import { LatestSiteAudit, reportStyles } from './latest-site-audit.js';
import { Ignoring } from './ignore.js';
import { t, num, checkTitle } from './localization.js';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { UMB_AUTH_CONTEXT } from '@umbraco-cms/backoffice/auth';
import { css, customElement, html, svg, nothing } from '@umbraco-cms/backoffice/external/lit';
import { AuditApi, localDate, type Blocker, type RunDto } from './audit-api.js';

interface Ranking { name: string; count: number }
type Point = Pick<RunDto, 'id' | 'startedAtUtc' | 'healthScore' | 'hasScore' | 'scoreVersion' | 'coverage' | 'priorityCounts' | 'comparableRunId' | 'truncated'> & { blockers?: Blocker[] };
interface Dashboard { pageCount: number; sites: { siteId: number; items: Point[] }[]; items: RunDto[]; problems: Ranking[]; pages: Ranking[] }

interface Scope { sites: { id: number; name: string; cultures: string[] }[]; all: boolean; categories: Record<string,string[]> }
interface Progress { processed: number; planned: number; status: string; canCancel: boolean }

@customElement('seogeoaudit-dashboard')
export default class DashboardElement extends UmbLitElement {
    private readonly api = new AuditApi(async () => (await this.getContext(UMB_AUTH_CONTEXT))?.getLatestToken() ?? '');
    private readonly ignoring = new Ignoring(this.api, () => this.requestUpdate());
    private request?: AbortController;
    private timer?: number;
    private report?: LatestSiteAudit;
    private runs: RunDto[] = [];
    private trends: Dashboard['sites'] = [];
    private problems: Ranking[] = [];
    private pages: Ranking[] = [];
    private busy = true;
    private running = false;
    private scope?: Scope;
    private siteId?: number;
    private categories = new Set<string>();
    private tracking?: string;
    private progress?: Progress;
    private currentStatus = '';
    private error = '';

    override connectedCallback() {
        super.connectedCallback();
        void this.refresh();
    }

    override disconnectedCallback() {
        this.request?.abort();
        window.clearTimeout(this.timer);
        this.report?.dispose();
        super.disconnectedCallback();
    }

    private async refresh(start = false, tracking?: string) {
        this.request?.abort();
        window.clearTimeout(this.timer);
        const { signal } = this.request = new AbortController();
        if (!tracking && !start) {
            this.progress = undefined;
            this.currentStatus = '';
            this.report?.dispose();
            this.report = undefined;
            this.runs = [];
            this.busy = true;
        }
        if (start) this.running = true;
        this.error = '';
        this.requestUpdate();
        try {
            if (!this.scope) {
                const scope = await this.api.request<Scope>('/runs/scope', signal);
                if (signal.aborted) return;
                this.scope = scope;
                this.siteId = scope.all ? undefined : scope.sites[0]?.id;
                this.categories = new Set(Object.keys(scope.categories).filter(k => !['Geo','Performance'].includes(k)));
            }
            if (!this.categories.size || !this.scope.sites.length) return;
            if (start) {
                this.progress = undefined;
                const checks = this.scope.categories;
                tracking = (await this.api.start({ full: true, siteId: this.siteId,
                    includeGeo: this.categories.has('Geo'), includePerformance: this.categories.has('Performance'),
                    onlyChecks: [...this.categories].flatMap(c => checks[c])
                }, signal)).runId;
            }
            const latest = tracking ? await this.api.run(tracking, signal)
                : (await this.api.runs({ siteAuditsOnly: true, siteId: this.siteId, pageSize: 1 }, signal)).items[0];
            if (signal.aborted) return;
            this.running = latest?.status === 'Running';
            this.currentStatus = tracking || this.running ? latest?.status ?? '' : '';
            this.tracking = tracking;
            if (tracking && this.running) {
                const progress = await this.api.request<Progress>('/runs/' + tracking + '/progress', signal);
                if (signal.aborted) return;
                this.progress = progress;
            }
            if (!this.running) this.progress = undefined;
            if (this.running) {
                this.timer = window.setTimeout(() => void this.refresh(false, tracking), 900);
                if (!this.busy) return;
            }
            if (latest?.status === 'Failed' || latest?.status === 'Cancelled')
                this.error = latest.errorMessage || t('The latest audit did not complete.');

            const query = new URLSearchParams();
            if (this.siteId) query.set('siteId', String(this.siteId));
            for (const category of this.categories) query.append('categories', category);
            const report = await this.api.request<Dashboard>('/dashboard?' + query, signal);
            if (signal.aborted) return;
            this.runs = report.items;
            this.trends = report.sites;
            this.problems = report.problems;
            this.pages = report.pages;
            this.report?.dispose();
            const run = report.items[0];
            const scope = this.scope;
            this.report = run ? new LatestSiteAudit(this.api, () => this.requestUpdate(), run, report.pageCount,
                this.singleSite?.name ?? (this.siteId ? this.siteName(this.siteId) : 'All sites'), id => this.siteName(id),
                { siteId: this.siteId, categories: [...this.categories] },
                [...this.categories].flatMap(c => scope.categories[c]).sort(), false, this.ignoring) : undefined;
            void this.report?.load();
        } catch (error) {
            if (signal.aborted) return;
            this.running = false;
            this.error = error instanceof Error ? error.message : t('Unable to load audits.');
        } finally {
            if (!signal.aborted) {
                this.busy = false;
                this.requestUpdate();
            }
        }
    }

    private async stop() {
        const id = this.tracking;
        if (!id) return;
        try {
            await this.api.request('/runs/' + id + '/cancel', this.request?.signal, {});
            if (this.isConnected && this.tracking === id) await this.refresh(false, id);
        } catch (e) {
            if (this.tracking === id && (e as Error).name !== 'AbortError') {
                this.error = (e as Error).message;
                this.requestUpdate();
            }
        }
    }

    private controls(scope: Scope) {
        return html`<fieldset ?disabled=${this.running}>
            <legend>${t('Audit scope')}</legend>
            ${scope.sites.length > 1 ? html`<label>${t('Site')} <select @change=${(e: Event) => {
                this.siteId = Number((e.target as HTMLSelectElement).value) || undefined;
                void this.refresh();
            }}>
                ${scope.all ? html`<option value="">${t('All sites')}</option>` : nothing}
                ${scope.sites.map(s => html`<option value=${s.id}>${s.name || t('Site')} · ${s.id}</option>`)}
            </select></label>` : scope.sites[0]?.name ?? t('No accessible sites.')}
            ${Object.keys(scope.categories).map(c => html`<label><input type="checkbox" .checked=${this.categories.has(c)}
                @change=${(e: Event) => {
                    if ((e.target as HTMLInputElement).checked) this.categories.add(c); else this.categories.delete(c);
                    void this.refresh();
                }}> ${c === 'Geo' ? 'GEO' : t(c)}</label>`)}
        </fieldset>`;
    }

    private siteName(id: number) {
        const site = this.scope?.sites.find(s => s.id === id);
        return (site?.name || t('Site')) + ' · ' + id;
    }

    private get singleSite() {
        return this.scope?.sites.length === 1 ? this.scope.sites[0] : undefined;
    }

    private label(run: Point) {
        if (this.singleSite) return this.singleSite.name;
        if (this.siteId) return this.siteName(this.siteId);
        return this.trends.filter(t => t.items.some(i => i.id === run.id))
            .map(t => this.siteName(t.siteId)).join(', ') || t('Site not recorded');
    }

    private trend(rows: Point[], name: string) {
        const points = [...rows].reverse().map((run, i, rows) => ({
            run, x: rows.length === 1 ? 250 : 12 + i * 476 / (rows.length - 1),
            y: 138 - run.healthScore * 1.24,
        }));
        return html`<section><h2>${t('Health trend')} · ${name}</h2>
            <svg viewBox="0 0 500 154" role="img" aria-label=${t('Health trend') + ' · ' + name}>
                ${[14, 76, 138].map(y => svg`<path d="M12 ${y} H488" stroke="currentColor" opacity=".14"/>`)}
                ${points.map((p, i) => {
                    const previous = points[i - 1];
                    if (!p.run.hasScore) return nothing;
                    const color = ['#767676', '#2478b8', '#7a4fb5', '#157652'][p.run.scoreVersion - 1] ?? '#7a4fb5';
                    return svg`
                        ${previous?.run.hasScore && previous.run.scoreVersion === p.run.scoreVersion
                            ? svg`<line x1=${previous.x} y1=${previous.y} x2=${p.x} y2=${p.y} stroke=${color} stroke-width="3"/>`
                            : nothing}
                        <circle cx=${p.x} cy=${p.y} r="4" fill=${color}>
                            <title>${rows === this.runs ? this.label(p.run) : name} · ${localDate(p.run.startedAtUtc)} · v${p.run.scoreVersion} · ${num(p.run.healthScore)}%</title>
                        </circle>`;
                })}
            </svg>
            <small>${points.length} ${t('completed audits · oldest to newest · v1 gray · v2 blue · v3 purple · v4 green')}</small>
        </section>`;
    }

    private issueTrends(rows: Point[], name: string, site?: number) {
        const axis = [...this.runs].reverse();
        const points = axis.map(r => rows.find(p => p.id === r.id));
        const latest = points.at(-1);
        const digits = Math.max(2, ...points.flatMap(p => p?.priorityCounts?.map(n => String(n).length) ?? []));
        const width = Math.max(240, points.length * (digits * 7 + 5));
        const date = (p: Point) => localDate(p.startedAtUtc);
        return html`<section class="issue-trends">
            <h2>Failed checks by priority · ${name}</h2>
            <small>${date(axis[0])} – ${date(axis.at(-1)!)} · ${axis.length} completed site audits</small>
            <div class="priority-grid">${priorities.map((key,i) => {
                const value = (p?: Point) => p?.hasScore ? p.priorityCounts?.[i] : undefined;
                const current = value(latest);
                const max = Math.max(1,...rows.map(p => value(p) ?? 0));
                return html`<article data-priority=${key}>
                    <h3>${label(key)}</h3>
                    ${current == null ? html`<strong>No data</strong>` : html`
                        <button @click=${() => {
                            this.report?.select('Failed',{priority:key, ...(site ? {siteId:site} : {})});
                            this.renderRoot.querySelector<HTMLElement>('.latest')?.focus();
                        }}>${current} issues</button>`}
                    <div class="bar-scroll" dir="rtl" tabindex="0" role="region" aria-label=${label(key) + ' audit history'}>
                        <svg dir="ltr" viewBox=${'0 0 ' + width + ' 150'} style=${'min-width:' + width + 'px'}
                            role="img" aria-label=${name + ' · ' + label(key)}>
                            <path d=${'M0 142H' + width} stroke="currentColor" opacity=".25"/>
                            ${points.map((p,j) => {
                                const n = value(p), x = (j+.5)*width/points.length;
                                const height = 120*(n ?? 0)/max;
                                const half = Math.min(14, width*.36/points.length);
                                return svg`<g>
                                    <title>${date(axis[j])} · ${n ?? 'No data'}</title>
                                    <text x=${x} y=${135-height} text-anchor="middle">${n ?? '–'}</text>
                                    ${n == null ? nothing : svg`<rect x=${x-half} y=${142-height} width=${2*half}
                                        height=${Math.max(1,height)} rx="1" fill="currentColor"/>`}
                                </g>`;
                            })}
                        </svg>
                    </div>
                </article>`;
            })}</div>
            <p>${latest ? (latest.priorityCounts?.[3] ?? 0) + ' check errors · ' +
                (latest.truncated || latest.coverage < 100 ? 'Incomplete coverage' : 'Coverage') + ' ' + num(latest.coverage) + '%' : 'No results in the latest audit'}</p>
            <details><summary>View counts by date</summary><div class="scroll"><table>
                <caption>${name} · Failed checks per audit</caption>
                <thead><tr><th>Date</th><th>P1</th><th>P2</th><th>P3</th><th>Errors</th><th>Recommendations</th><th>Coverage</th></tr></thead>
                <tbody>${axis.map((run,j) => {
                    const p = points[j];
                    return html`<tr><th scope="row">${date(run)}</th>
                        ${[0,1,2,3,4].map(i => html`<td>${p && (p.hasScore || i >= 3) ? p.priorityCounts?.[i] ?? '—' : '—'}</td>`)}
                        <td>${p ? num(p.coverage) + '%' + (p.truncated ? ' (partial)' : '') : '—'}</td></tr>`;
                })}</tbody></table></div></details>
        </section>`;
    }

    private jump(status: string, key?: string, page = false) {
        this.report?.select(status, key ? page ? { url: key, exactUrl: true } : { checkId: key } : {});
        const block = this.renderRoot.querySelector<HTMLElement>('.latest');
        block?.focus();
        block?.scrollIntoView({ block: 'start' });
    }

    private ranking(title: string, rows: Ranking[], empty: string) {
        return html`<section><h2>${title}</h2>
            ${rows.length ? html`<ol>${rows.map(({name: key, count}) => html`
                <li><button class="jump" @click=${() => this.jump('Failed', key, rows === this.pages)}>${checkTitle(key)}</button><b>${count}</b></li>`)}</ol>` : html`<p>${empty}</p>`}
        </section>`;
    }

    override render() {
        const last = this.runs[0];
        const score = last?.healthScore ?? 0;
        const color = score < 50 ? '#c3313a' : score < 80 ? '#d66c10' : '#128253';
        return html`
            <header><div><h1>${t('SEO & GEO audit')}</h1>
                <small>${last ? t('Last completed') + ' · ' + localDate(last.startedAtUtc) : t('Site health')}</small></div>
                <button ?disabled=${this.running || this.busy} @click=${() => this.refresh()}>${t('Refresh')}</button>
                <button ?disabled=${this.running || this.busy || !this.categories.size || !this.scope?.sites.length} @click=${() => this.refresh(true)}>
                    ${this.running ? t('Running…') : t('Run audit')}</button>
            </header>
            ${this.scope ? this.controls(this.scope) : nothing}
            ${this.error ? html`<aside role="alert">${this.error}
                </aside>` : nothing}
            <div role="status">${t(this.currentStatus)}
                ${this.progress ? html` · ${this.progress.processed} / ${this.progress.planned} ${t('pages processed')}
                    <progress aria-label=${t('Page progress')} max=${this.progress.planned || 1} value=${this.progress.processed}></progress>
                    ${this.running && this.progress.canCancel ? html`<button @click=${this.stop}>${t('Stop audit')}</button>` : nothing}` : nothing}
            </div>
            ${this.busy ? html`<main aria-label=${t('Loading audits')} aria-busy="true">
                ${[1,2,3,4].map(() => html`<section class="loading"></section>`)}</main>`
            : !this.scope ? nothing
            : !this.categories.size ? html`<section>${t('Select at least one category.')}</section>`
            : !last ? html`<section>${t('No completed audits yet.')}</section>`
            : html`<h2>${this.singleSite || this.siteId ? this.label(last) : t('All sites · combined results')}</h2>
                ${this.singleSite || this.siteId ? nothing : html`<p>${t('Sites in the latest audit')} · ${this.label(last)}</p>`}
                <main>
                <section><h2>${t('Health score')}</h2><div class="score">
                    ${last.hasScore ? html`<svg viewBox="0 0 120 120" role="img" aria-label=${t('{0}% health', num(score))}>
                        <circle cx="60" cy="60" r="51" fill="none" stroke="currentColor" opacity=".1" stroke-width="10"/>
                        <circle cx="60" cy="60" r="51" pathLength="100" fill="none" stroke=${color}
                            stroke-width="10" stroke-dasharray=${score + ' 100'} transform="rotate(-90 60 60)"/>
                        <text x="60" y="66" text-anchor="middle" fill="currentColor" font-weight="700">${num(score)}%</text>
                    </svg>` : html`<strong>${t('No data')}</strong>`}
                    <div><strong>${last.passedChecks} / ${last.totalChecks}</strong> passed
                        <button class="jump" @click=${() => this.jump('Failed')}>${last.failedChecks} ${t('failed')}</button></div>
                </div>
                ${limits(last.metrics?.blockers, last.metrics?.capped, id => this.siteName(id))}
                <p>v${last.scoreVersion} · ${t('Coverage')} ${num(last.coverage)}%</p>
                ${last.metrics ? html`
                    <p>${last.skippedChecks} ${t('skipped')} · <button class="jump" @click=${() => this.jump('Error')}>${last.errorChecks} ${t('errors')}</button></p>
                    <details><summary>${t('SEO, GEO & categories')}</summary>
                    ${Object.entries({ SEO: last.metrics.seo, 'GEO Readiness': last.metrics.geo, ...last.metrics.categories })
                        .map(([name, value]) => html`<p>${t(name)} · ${value.hasScore ? num(value.healthScore) + '%' : t('No data')} · ${t('Coverage')} ${num(value.coverage)}%</p>`)}
                    </details>` : nothing}
                </section>
                ${this.trend(this.runs, this.singleSite || this.siteId ? this.label(last) : t('All sites combined'))}
                ${this.singleSite || this.siteId ? nothing : this.trends.map(t => this.trend(t.items, this.siteName(t.siteId)))}
                ${this.issueTrends(this.runs, this.singleSite || this.siteId ? this.label(last) : 'All sites combined')}
                ${this.singleSite || this.siteId ? nothing : this.trends.map(t => this.issueTrends(t.items,this.siteName(t.siteId),t.siteId))}
                ${this.report?.render(this.running || !!this.error)}
                ${this.ranking(t('Top 10 problems'), this.problems, t('No failed checks.'))}
                ${this.ranking(t('Top 10 pages by issues'), this.pages, t('No page-level failures.'))}
                ${this.ignoring.list(id => this.siteName(id))}
            </main>`}
        `;
    }

    static override styles = [css`
        :host{overflow-wrap:anywhere}button,select{max-width:100%;white-space:normal}header,footer{flex-wrap:wrap}
        :host {display:block;padding:clamp(16px,3vw,36px);color:var(--uui-color-text,#202b40)}
        header,aside,.score,li {display:flex;align-items:center;justify-content:space-between;gap:16px}
        fieldset {display:flex;flex-wrap:wrap;align-items:center;gap:14px;border:1px solid #8796af55;border-radius:10px;margin:12px 0;padding:16px}
        legend{font-weight:bold} select{font:inherit;padding:6px;border-radius:5px;border:1px solid #8796af}
        progress {margin:0 12px;accent-color:#128253}
        h1,h2 {margin:0 0 8px} h2 {font-size:17px} small {opacity:.78}
        section,aside {background:var(--uui-color-surface,white);border-radius:10px;padding:22px;min-width:0}
        .issue-trends{grid-column:1/-1}
        .priority-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,220px),1fr));gap:16px;margin-top:16px}
        .priority-grid article{min-width:0;border:1px solid #8796af55;border-radius:8px;padding:14px}
        .priority-grid h3{margin:0 0 12px}
        .bar-scroll{overflow-x:auto;margin-top:12px;scrollbar-width:thin}
        .priority-grid svg{display:block;color:#236197}
        .priority-grid text{fill:var(--uui-color-text,#202b40);font-size:12px;font-weight:600;font-variant-numeric:tabular-nums}
        [data-priority=P1] svg{color:#bd4136}
        [data-priority=P2] svg{color:#a76a0e}
        .issue-trends summary{cursor:pointer}
        .scroll{overflow:auto} table{width:100%} th,td{padding:7px;text-align:left}
        main {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,360px),1fr));gap:18px}
        @media(min-width:1000px){main{grid-template-columns:1fr 1.35fr}}
        header {flex-wrap:wrap} header div {margin-right:auto}
        header,aside,[role=status]:not(:empty) {margin-bottom:20px}
        aside {border-left:4px solid #c3313a}
        button {border:none;border-radius:6px;color:white;background:#235681;padding:12px 18px;font:inherit;cursor:pointer}
        button:disabled {opacity:.6;cursor:wait}
        .score {justify-content:center;flex-wrap:wrap} .score svg {width:160px} strong {font-size:22px;display:block}
        svg {width:100%;max-height:180px} ol {margin:0;padding:0}
        li {padding:10px 0;border-bottom:1px solid var(--uui-color-border,#ddd);overflow-wrap:anywhere}
        .loading {height:175px;background:linear-gradient(100deg,#8796af18,#8796af38,#8796af18);background-size:200%}
        @media(prefers-reduced-motion:no-preference){.loading{animation:pulse 1.5s infinite}}
        @keyframes pulse {to{background-position:200%}}
    `, reportStyles];
}
