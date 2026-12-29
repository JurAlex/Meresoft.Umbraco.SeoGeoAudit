import { priorityBar, label, limits } from './priorities.js';
import { css, html, nothing } from '@umbraco-cms/backoffice/external/lit';
import { AuditApi, localDate, type PageResponse, type ResultDto, type ResultsFilter, type RunDto } from './audit-api.js';
import { resolution, breakdown } from './resolution.js';
import { checkTitle } from './localization.js';

type Group = 'Umbraco' | 'Developer' | 'Recommendation' | 'NotApplicable' | 'Error' | 'Passed' | 'Skipped' | 'All';
type Page = PageResponse<ResultDto>;
const labels = { Umbraco: 'Fix in Umbraco', Developer: 'Developer', Recommendation: 'Recommendations', Error: 'Check errors',
    Passed: 'Passed', Skipped: 'Skipped', NotApplicable: 'Not applicable', All: 'All results' };
const levels = { Critical: 'Critical', Warning: 'Warning', Info: 'Info', Recommendation: 'Recommendation' };

export class LatestSiteAudit {
    private request?: AbortController;
    private results = new Map<Group, Page>();
    private status = 'Issues';
    private filters: ResultsFilter = {};
    private error = '';
    private loading = false;
    private timer?: number;
    private sort = 'priority';
    private descending = false;
    private exportRequest?: AbortController;
    private exportError = '';

    private async download(format: string) {
        const { signal } = this.exportRequest = new AbortController();
        this.exportError = '';
        this.update();
        try {
            await this.api.download(this.run.id, format, signal);
        } catch (e) {
            if (!signal.aborted) this.exportError = (e as Error).message;
        } finally {
            this.exportRequest = undefined;
            this.update();
        }
    }

    dispose() {
        this.cancel();
        this.exportRequest?.abort();
    }

    constructor(private api: AuditApi, private update: () => void, private run: RunDto,
        private pages: number, private site: string, private siteName: (id: number) => string,
        private scope: { siteId?: number; categories: string[] }, private checks: string[], private history = false) {}

    cancel() {
        this.request?.abort();
        window.clearTimeout(this.timer);
    }

    private groups(): Group[] {
        if (this.status === 'Issues') return ['Umbraco', 'Developer', 'Recommendation', 'Error'];
        if (this.status === 'Failed') return ['Umbraco', 'Developer', 'Recommendation'];
        return [this.status as Group];
    }

    async load(group?: Group, page = 1) {
        this.cancel();
        const { signal } = this.request = new AbortController();
        this.loading = true;
        this.error = '';
        if (!group) this.results.clear();
        this.update();
        try {
            const data = await Promise.all((group ? [group] : this.groups()).map(async key => {
                const criteria: ResultsFilter = key === 'Umbraco' || key === 'Developer' || key === 'Recommendation'
                    ? { target: key } : key === 'All' ? {} : { status: key };
                return [key, await this.api.results(this.run.id, {
                    ...this.scope, ...this.filters, ...criteria, sort: this.sort, descending: this.descending, page, pageSize: 20
                }, signal)] as const;
            }));
            if (!signal.aborted) for (const [key, rows] of data) this.results.set(key, rows);
        } catch (e) {
            if (!signal.aborted) this.error = (e as Error).message;
        } finally {
            if (!signal.aborted) { this.loading = false; this.update(); }
        }
    }

    select(status = 'Issues', filters: ResultsFilter = {}) {
        this.status = status;
        this.filters = filters;
        void this.load();
    }

    private filter(label: string, key: 'severity' | 'category' | 'checkId', values: string[]) {
        return html`<label>${label}<select @change=${(e: Event) => {
            this.filters[key] = (e.target as HTMLSelectElement).value;
            if (key === 'category') this.filters.checkId = '';
            void this.load();
        }}><option value="" .selected=${!this.filters[key]}>All</option>
            ${values.map(v => html`<option value=${v} .selected=${this.filters[key] === v}>
                ${key === 'severity' ? levels[v as keyof typeof levels] : checkTitle(v)}</option>`)}
        </select></label>`;
    }

    private measurements(r: ResultDto) {
        if (!r.detailsJson || !r.checkId.startsWith('perf.')) return nothing;
        try {
            const data = JSON.parse(r.detailsJson);
            return ['mobile','desktop'].map(device => {
                const values = ['Lcp','Inp','Cls','Fcp','Ttfb'].filter(k => Number.isFinite(data?.[device]?.[k]));
                return values.length ? html`<p>${device} · ${values.map(k => k + ' ' + data[device][k]).join(' · ')}</p>` : nothing;
            });
        } catch { return nothing; }
    }

    private row(r: ResultDto) {
        return html`<details data-result=${r.id} ?open=${this.history}>
            <summary>
                <span class="badge" data-level=${r.priority || r.status}>${r.diagnostic ? 'CMS diagnostic' : r.priority === 'R' ? label('R') : label(r.priority) + ' ' + r.severity}</span>
                <strong>${checkTitle(r.checkId)}</strong> · ${r.category} · ${r.status === 'NotApplicable' ? 'Not applicable' : r.status}
                <small>${r.scope} ${r.siteId ? this.siteName(r.siteId) : ''} ${r.culture} · ${r.pageUrl}${r.profile && r.profile !== 'default' ? ' · Profile ' + r.profile : ''}</small>
                ${r.message ? html`<span class="message">${r.message}</span>` : nothing}
            </summary>
            <code>${r.checkId}</code> · ${r.durationMs} ms
            ${resolution(r)}
            ${this.measurements(r)}
            ${r.documentKey ? html`<a href=${'/umbraco/section/content/workspace/document/edit/' + r.documentKey}>Open document</a>` : nothing}
        </details>`;
    }

    private section(key: Group, data: Page) {
        return html`<article data-group=${key}>
            <h3>${labels[key]} · ${data.total}</h3>
            ${breakdown(data.priorityCounts)}
            ${key === 'Recommendation' && data.total ? html`<p>Optional advice and CMS diagnostics. They do not affect the score.</p>` : nothing}
            ${key === 'Developer' && data.total ? html`<p>Review code, configuration or field mappings. Some findings need diagnosis.</p>` : nothing}
            ${data.items.map(row => this.row(row))}
            ${data.total > 20 ? html`<footer>
                <button ?disabled=${this.loading || data.page === 1} @click=${() => this.load(key, data.page - 1)}>Previous results</button>
                Page ${data.page} of ${Math.ceil(data.total / 20)}
                <button ?disabled=${this.loading || data.page * 20 >= data.total} @click=${() => this.load(key, data.page + 1)}>Next results</button>
            </footer>` : nothing}
        </article>`;
    }

    render(previous: boolean) {
        const run = this.run;
        const total = [...this.results.values()].reduce((sum, data) => sum + data.total, 0);
        const clean = this.status === 'Issues' && !run.failedChecks && !run.errorChecks && run.hasScore;
        return html`<section class="latest" tabindex="-1" data-run=${run.id} aria-label=${this.history ? 'Audit results' : 'Latest site audit'}>
            <header><h2>${this.history ? 'Audit results' : 'Latest site audit'}</h2>
                <div class="exports" role="group" aria-label="Export full audit">Export full audit
                    ${['csv','json','md'].map(format => html`<button ?disabled=${!!this.exportRequest}
                        @click=${() => this.download(format)}>${format === 'md' ? 'Markdown' : format.toUpperCase()}</button>`)}
                </div>
            </header>
            ${this.exportError ? html`<aside role="alert">${this.exportError}</aside>` : nothing}
            ${previous ? html`<p>Showing the previous completed audit.</p>` : nothing}
            ${this.history ? nothing : html`<p>${this.site} · ${localDate(run.finishedAtUtc || run.startedAtUtc)} · ${this.pages} pages · ${run.failedChecks} failed · ${run.errorChecks ?? 0} errors</p>`}
            ${this.history ? limits(run.metrics?.blockers, run.metrics?.capped, this.siteName) : nothing}
            ${run.errorMessage || run.coverage < 100 ? html`<p>Incomplete coverage · ${run.errorMessage || run.coverage + '%'}</p>` : nothing}
            ${run.priorityCounts ? priorityBar(run.priorityCounts,
                this.filters.priority || (this.status === 'Error' ? 'Error' : ''), key =>
                    this.select(key === 'Error' ? 'Error' : key ? 'Failed' : 'Issues', key && key !== 'Error' ? {priority:key} : {})) : nothing}
            ${this.filters.siteId ? html`<p>Filtered to ${this.siteName(this.filters.siteId)}</p>` : nothing}
            <div class="filters">
                <label>${this.history ? 'Check status' : 'Status'}<select @change=${(e: Event) => this.select((e.target as HTMLSelectElement).value, {...this.filters,priority:undefined})}>
                    ${['Issues','Failed','Error','Passed','Skipped','NotApplicable','All'].map(v => html`<option value=${v} .selected=${v === this.status}>
                        ${v === 'Issues' ? 'Failed + Error' : v === 'NotApplicable' ? 'Not applicable' : v}</option>`)}
                </select></label>
                ${this.filter(this.history ? 'Check severity' : 'Severity', 'severity', Object.keys(levels))}
                ${this.filter(this.history ? 'Check category' : 'Category', 'category', this.scope.categories)}
                ${this.history ? nothing : this.filter('Check', 'checkId', this.checks)}
                <label>Page URL<input type="search" .value=${this.filters.url ?? ''} @input=${(e: Event) => {
                    this.cancel();
                    this.filters.url = (e.target as HTMLInputElement).value.trim();
                    this.filters.exactUrl = false;
                    this.timer = window.setTimeout(() => void this.load(), 250);
                }}></label>
                <button @click=${() => this.select()}>Reset filters</button>
            </div>
            <div class="ordering">
                <label>Sort by<select @change=${(e: Event) => {
                    this.sort = (e.target as HTMLSelectElement).value;
                    void this.load();
                }}>
                    <option value="priority">Priority</option><option value="check">Check ID</option>
                    <option value="url">Page URL</option><option value="duration">Duration</option>
                </select></label>
                <button @click=${() => { this.descending = !this.descending; void this.load(); }}>
                    ${this.descending ? '↓ Descending' : '↑ Ascending'}
                </button>
            </div>
            ${this.error ? html`<aside role="alert">${this.error}<button @click=${() => this.load()}>Retry</button></aside>` :
            html`<p role="status">${this.loading ? 'Loading results…' : total ? total + ' matching results' :
                clean ? 'No issues found.' : 'No matching results.'}</p>
                ${[...this.results].map(([key,data]) => this.section(key,data))}`}
        </section>`;
    }
}

export const reportStyles = css`
    .latest{display:block;grid-column:1/-1;scroll-margin-top:24px}
    .latest .filters,.latest footer{display:flex;flex-wrap:wrap;gap:12px;align-items:end}
    .priorities{display:flex;flex-wrap:wrap;gap:8px;margin-bottom:16px}
    .priorities button{padding:9px 14px}
    .exports,.ordering{display:flex;gap:8px;align-items:center;flex-wrap:wrap}
    .latest .exports{margin:0}
    .ordering{margin-top:14px;align-items:end;max-width:340px}
    .latest label{display:grid;gap:5px;font-weight:600;min-width:0;max-width:100%;flex:1 1 155px}
    .latest select,.latest input{width:100%;min-width:0;box-sizing:border-box;font:inherit;padding:9px;border:1px solid #8796af;border-radius:6px}
    .latest article{border-top:1px solid #8796af55;margin-top:16px}
    .latest summary{cursor:pointer;line-height:1.55;padding:13px 0}
    .latest details{border-top:1px solid #8796af44}
    .latest details[open]{padding-bottom:18px}
    .latest summary strong{display:inline;font-size:1em}
    .latest small,.latest .message{display:block;margin-top:4px}
    .latest footer{align-items:center;margin-top:16px}
    .badge{display:inline-block;font-size:.86em;font-weight:600;border-radius:5px;padding:2px 8px;margin-right:8px;background:#e6effc;color:#174979}
    .badge[data-level=P1],.badge[data-level=Error]{background:#ffe5e3;color:#932d22}
    .badge[data-level=P2]{background:#fff1cf;color:#704908}
    .limits{margin:12px 0;padding:10px 14px 10px 30px;border-left:3px solid #ca3039;background:#d732381c}
    button.jump{background:transparent;color:inherit;text-decoration:underline;text-align:left;padding:4px 0}
`;
