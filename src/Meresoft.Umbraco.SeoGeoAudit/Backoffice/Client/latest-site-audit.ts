import { priorityBar, label, limits } from './priorities.js';
import { css, html, nothing } from '@umbraco-cms/backoffice/external/lit';
import { AuditApi, localDate, type GroupBy, type FindingGroup, type PageResponse, type ProblemDto, type ProblemPlace, type ResultDto, type ResultsFilter, type RunDto } from './audit-api.js';
import { resolution, breakdown } from './resolution.js';
import { checkTitle, t } from './localization.js';

type Group = 'Umbraco' | 'Developer' | 'Recommendation' | 'NotApplicable' | 'Ignored' | 'Error' | 'Passed' | 'Skipped' | 'All';
type Page = PageResponse<ResultDto>;
const labels = { Umbraco: 'Fix in Umbraco', Developer: 'Developer', Recommendation: 'Recommendations', Error: 'Check errors',
    Ignored: 'Ignored failures', Passed: 'Passed', Skipped: 'Skipped', NotApplicable: 'Not applicable', All: 'All results' };
const levels = { Critical: 'Critical', Warning: 'Warning', Info: 'Info', Recommendation: 'Recommendation' };

/** Pages of an opened problem. */
interface Opened { place?: ProblemPlace; data?: Page; error?: string; request?: AbortController }

export class LatestSiteAudit {
    private view: 'problems' | 'findings' = 'problems';
    private by?: GroupBy;
    private buckets?: PageResponse<FindingGroup>;
    private problems: ProblemDto[] = [];
    private opened = new Map<string, Opened>();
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
        this.closeProblems();
    }

    private closeProblems() {
        for (const entry of this.opened.values()) entry.request?.abort();
        this.opened.clear();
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
            if (this.view === 'problems') {
                this.closeProblems();
                if (this.by) {
                    const data = await this.api.findingGroups(this.run.id, {
                        ...this.scope, ...this.filters, by: this.by, page, pageSize: 20,
                        status: this.status === 'Issues' ? undefined : this.status as 'Failed' | 'Error'
                    }, signal);
                    if (!signal.aborted) this.buckets = data;
                    return;
                }
                const { items } = await this.api.problems(this.run.id, { siteId: this.filters.siteId ?? this.scope.siteId,
                    categories: this.scope.categories, url: this.filters.url }, signal);
                if (!signal.aborted) this.problems = items;
                return;
            }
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
        const reload = !!this.by || this.view === 'findings' || filters.exactUrl || (filters.siteId !== this.filters.siteId) || (filters.url ?? '') !== (this.filters.url ?? '');
        this.status = status;
        this.filters = filters;
        // A single page is easier to read as a list of its findings.
        if (filters.exactUrl) { this.view = 'findings'; this.by = undefined; }
        if (reload || this.error) void this.load(); else this.update();
    }

    private show(view: 'problems' | 'findings', by?: GroupBy) {
        if (this.view === view && this.by === by) return;
        this.by = by;
        this.buckets = undefined;
        delete this.filters.documentType;
        delete this.filters.templateId;
        delete this.filters.missingGroup;
        this.view = view;
        if (view === 'problems') {
            this.filters.exactUrl = false;
            if (!['Issues','Failed','Error'].includes(this.status)) this.status = 'Issues';
        }
        void this.load();
    }

    // The list is short and already loaded, so these filters need no request.
    private visibleProblems() {
        const { priority, severity, category, checkId } = this.filters;
        return this.problems.filter(p => (this.status === 'Issues' || p.status === this.status) && (!priority || p.priority === priority) &&
            (!severity || p.severity === severity) && (!category || p.category === category) && (!checkId || p.checkId === checkId));
    }

    private async openProblem(problem: ProblemDto, page = 1, place?: ProblemPlace) {
        const key = problem.checkId + problem.status + problem.severity;
        const entry = this.opened.get(key) ?? {};
        entry.request?.abort();
        const { signal } = entry.request = new AbortController();
        entry.place = place;
        entry.error = undefined;
        this.opened.set(key, entry);
        this.update();
        try {
            const data = await this.api.results(this.run.id, { siteId: this.filters.siteId ?? this.scope.siteId, url: this.filters.url,
                checkId: problem.checkId, status: problem.status, severity: problem.severity, documentType: place?.documentType,
                templateId: place?.templateId, sort: 'url', page, pageSize: 20 }, signal);
            if (!signal.aborted) entry.data = data;
        } catch (e) {
            if (!signal.aborted) entry.error = (e as Error).message;
        } finally {
            if (!signal.aborted) this.update();
        }
    }

    private showGroup(row: FindingGroup) {
        const by = this.by!;
        const filters = { ...this.filters };
        if (by === 'page' && row.url) { filters.url = row.url; filters.exactUrl = true; }
        else if (by === 'documentType' && row.documentType) filters.documentType = row.documentType;
        else if (by === 'template' && row.templateId != null) filters.templateId = row.templateId;
        else filters.missingGroup = by;
        this.by = undefined;
        this.view = 'findings';
        this.select(this.status, filters);
    }

    private groupedRows() {
        const data = this.buckets;
        if (!data || this.loading) return nothing;
        return html`${data.items.map(row => html`<article>
            <button @click=${() => this.showGroup(row)}>${row.url ?? row.documentType ?? row.template ?? t('Unassigned')}</button>
            ${t('{0} unique pages · {1} findings', row.pages, row.occurrences)}
        </article>`)}
        ${data.total > data.pageSize ? html`<footer>
            <button ?disabled=${data.page === 1} @click=${() => this.load(undefined, data.page - 1)}>${t('Previous groups')}</button>
            ${data.page} / ${Math.ceil(data.total / data.pageSize)}
            <button ?disabled=${data.page * data.pageSize >= data.total} @click=${() => this.load(undefined, data.page + 1)}>${t('Next groups')}</button>
        </footer>` : nothing}`;
    }

    private cause(problem: ProblemDto) {
        if (problem.cause === 'Layout') return t('Likely cause: shared layout. Every affected template shows the problem on nearly all of its pages.');
        if (problem.cause === 'Pages') return t('Likely cause: individual pages. Template evidence is inconclusive.');
        const place = problem.places.find(p => p.affected >= 3 && p.affected * 10 >= p.checked * 9);
        return problem.cause && place ? t('Likely cause: template {0}', place.template ?? place.documentType) : '';
    }

    private problem(p: ProblemDto) {
        const entry = this.opened.get(p.checkId + p.status + p.severity);
        const data = entry?.data;
        const pages = p.scope === 'Page';
        return html`<details data-problem=${p.checkId} @toggle=${(e: Event) => {
                if ((e.target as HTMLDetailsElement).open && e.target === e.currentTarget && !entry) void this.openProblem(p);
            }}>
            <summary>
                <span class="badge" data-level=${p.priority || p.status}>${p.diagnostic ? 'CMS diagnostic' : p.status === 'Error' ? label('Error') : p.priority === 'R' ? label('R') : label(p.priority ?? '') + ' ' + p.severity}</span>
                <strong>${checkTitle(p.checkId)}</strong> · ${p.category} · ${t(pages ? p.count === 1 ? '{0} page' : '{0} pages' : p.count === 1 ? '{0} place' : '{0} places', p.count)}
                <small>${this.cause(p)}</small>
            </summary>
            <code>${p.checkId}</code>
            ${p.places.length ? html`<ul>${p.places.map(place => html`<li>
                ${place.documentType} · ${place.template ?? t('no template')} · ${t('{0} of {1} pages', place.affected, place.checked)}
                <button class="jump" aria-pressed=${entry?.place === place} @click=${() => this.openProblem(p, 1, entry?.place === place ? undefined : place)}>
                    ${entry?.place === place ? t('Show all pages') : t('Show only these pages')}</button></li>`)}</ul>
                ${p.placeCount > p.places.length ? html`<p>${t('{0} more document types and templates are affected.', p.placeCount - p.places.length)}</p>` : nothing}` : nothing}
            ${entry?.error ? html`<aside role="alert">${entry.error}<button @click=${() => this.openProblem(p, 1, entry.place)}>Retry</button></aside>`
                : !data ? html`<p role="status">Loading results…</p>` : html`
                ${data.items.map(row => this.row(row, true))}
                ${data.total > 20 ? html`<footer>
                    <button ?disabled=${data.page === 1} @click=${() => this.openProblem(p, data.page - 1, entry?.place)}>${t('Previous pages')}</button>
                    Page ${data.page} of ${Math.ceil(data.total / 20)}
                    <button ?disabled=${data.page * 20 >= data.total} @click=${() => this.openProblem(p, data.page + 1, entry?.place)}>${t('Next pages')}</button>
                </footer>` : nothing}`}
        </details>`;
    }

    private filter(label: string, key: 'severity' | 'category' | 'checkId', values: string[]) {
        return html`<label>${label}<select @change=${(e: Event) => {
            this.filters[key] = (e.target as HTMLSelectElement).value;
            if (key === 'category') this.filters.checkId = '';
            if (this.view === 'problems' && !this.by) this.update(); else void this.load();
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

    private decisions = new Map<number, { active: boolean; rule: {
        id: string; scope: string; documentId?: number; documentType?: string; checkId: string; reason: string;
        author: number; createdUtc: string; untilUtc?: string; restoredUtc?: string; restoredBy?: number;
    }}[]>();
    private decisionStatus = '';

    private async exceptions(site: number, action?: { id: string } | { resultId: string; scope: string; reason: string; untilUtc?: string }) {
        try {
            if (action) {
                if ('id' in action) await this.api.request('/ignores/' + action.id + '/restore?siteId=' + site, undefined, {});
                else await this.api.request('/ignores', undefined, action);
            }
            this.decisions.set(site, await this.api.request('/ignores?siteId=' + site));
            this.decisionStatus = action ? t('Saved for future audits.') : '';
        } catch (error) { this.decisionStatus = (error as Error).message; }
        this.update();
    }

    private exceptionForm(row: ResultDto) {
        const site = row.siteId;
        if (!row.canIgnore || !site || !['Failed', 'Ignored'].includes(row.status)) return nothing;
        return html`<details><summary>${t('Manage exceptions')}</summary>
            ${row.status === 'Failed' ? html`<form @submit=${(event: SubmitEvent) => {
                event.preventDefault();
                const data = new FormData(event.currentTarget as HTMLFormElement);
                const expiry = data.get('until');
                void this.exceptions(site, { resultId: row.id, scope: String(data.get('scope')), reason: String(data.get('reason')),
                    untilUtc: expiry ? String(expiry) + ':00Z' : undefined });
            }}>
            <label>${t('Ignore for')}<select name="scope">
                ${row.documentId ? html`<option value="page">${t('This page')}</option>` : nothing}
                ${row.documentType ? html`<option value="documentType">${row.documentType}</option>` : nothing}
                <option value="site">${t('This site')}</option>
            </select></label>
            <label>${t('Reason')}<input name="reason" required maxlength="500"></label>
            <label>${t('Until (UTC)')}<input type="datetime-local" name="until"></label>
            <button type="submit">${t('Ignore in future audits')}</button></form>` : nothing}
            <button @click=${() => this.exceptions(site)}>${t('Exception history')}</button>
            <output>${this.decisionStatus}</output>
            ${this.decisions.get(site)?.filter(item => item.rule.checkId === row.checkId).map(({rule,active}) => html`<p>
                ${rule.scope} ${rule.documentId ?? rule.documentType} · ${rule.reason} · #${rule.author} · ${localDate(rule.createdUtc)}
                ${rule.untilUtc ? t('Until (UTC)') + ' ' + rule.untilUtc : ''}
                ${rule.restoredUtc ? html`${t('Restored')} #${rule.restoredBy} · ${localDate(rule.restoredUtc)}` : nothing}
                ${active ? html`<button @click=${() => this.exceptions(site, { id: rule.id })}>${t('Restore')}</button>` : nothing}
            </p>`)}
        </details>`;
    }

    private row(r: ResultDto, nested = false) {
        return html`<details class=${nested ? 'nested' : ''} data-result=${r.id} ?open=${this.history && !nested}>
            <summary>${nested ? html`<strong>${r.pageUrl || t('Whole installation')}</strong> ${r.culture}` : html`
                <span class="badge" data-level=${r.priority || r.status}>${r.diagnostic ? 'CMS diagnostic' : r.priority === 'R' ? label('R') : label(r.priority) + ' ' + r.severity}</span>
                <strong>${checkTitle(r.checkId)}</strong> · ${r.category} · ${r.status === 'NotApplicable' ? 'Not applicable' : r.status}
                <small>${r.scope} ${r.siteId ? this.siteName(r.siteId) : ''} ${r.culture} · ${r.pageUrl}${r.profile && r.profile !== 'default' ? ' · Profile ' + r.profile : ''}</small>`}
                ${r.message ? html`<span class="message">${r.message}</span>` : nothing}
            </summary>
            <code>${r.checkId}</code> · ${r.durationMs} ms
            ${this.exceptionForm(r)}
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
        const grouped = this.view === 'problems';
        const problems = grouped ? this.visibleProblems() : [];
        const total = this.by ? this.buckets?.total ?? 0 : grouped ? problems.length : [...this.results.values()].reduce((sum, data) => sum + data.total, 0);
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
            ${run.metrics?.geo ? html`<p>${t('GEO Readiness')} · ${run.metrics.geo.hasScore ? run.metrics.geo.healthScore + '%' : t('No data')}
                · ${t('Experimental GEO recommendations')} · ${run.metrics.geoRecommendations ?? '—'}</p>
                <small>${t('Readiness evaluates published content and technical signals. It does not measure visibility in generative models.')}</small>` : nothing}
            ${this.history ? limits(run.metrics?.blockers, run.metrics?.capped, this.siteName) : nothing}
            ${run.errorMessage || run.coverage < 100 ? html`<p>Incomplete coverage · ${run.errorMessage || run.coverage + '%'}</p>` : nothing}
            ${run.priorityCounts ? priorityBar(run.priorityCounts,
                this.filters.priority || (this.status === 'Error' ? 'Error' : ''), key =>
                    this.select(key === 'Error' ? 'Error' : key ? 'Failed' : 'Issues', key && key !== 'Error' ? {priority:key} : {})) : nothing}
            ${this.filters.siteId ? html`<p>Filtered to ${this.siteName(this.filters.siteId)}</p>` : nothing}
            <div class="exports views" role="group" aria-label=${t('View')}>
                <button aria-pressed=${grouped && !this.by} @click=${() => this.show('problems')}>${t('By problem')}</button>
                ${(['page','documentType','template'] as const).map(by => html`<button aria-pressed=${this.by === by}
                    @click=${() => this.show('problems', by)}>${t(by === 'page' ? 'By page' : by === 'documentType' ? 'By document type' : 'By template')}</button>`)}
                <button aria-pressed=${!grouped} @click=${() => this.show('findings')}>${t('All findings')}</button>
            </div>
            <div class="filters">
                <label>${this.history ? 'Check status' : 'Status'}<select @change=${(e: Event) => this.select((e.target as HTMLSelectElement).value, {...this.filters,priority:undefined})}>
                    ${(grouped ? ['Issues','Failed','Error'] : ['Issues','Failed','Error','Passed','Skipped','NotApplicable','Ignored','All']).map(v => html`<option value=${v} .selected=${v === this.status}>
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
            ${grouped ? nothing : html`<div class="ordering">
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
            </div>`}
            ${this.error ? html`<aside role="alert">${this.error}<button @click=${() => this.load()}>Retry</button></aside>` :
            html`<p role="status">${this.loading ? 'Loading results…' : this.by && total ? t('{0} groups', total) : grouped && total ? t('{0} problems · {1} findings', total, problems.reduce((sum, p) => sum + p.count, 0)) : total ? total + ' matching results' :
                clean ? 'No issues found.' : 'No matching results.'}</p>
                ${this.by ? this.groupedRows() : grouped ? this.loading ? nothing : problems.map(p => this.problem(p)) : [...this.results].map(([key,data]) => this.section(key,data))}`}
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
    .latest .views{margin:8px 0 14px}
    .views button[aria-pressed=false]{background:transparent;color:inherit;border:1px solid #8796af}
    .latest .nested{margin-left:18px}
    .limits{margin:12px 0;padding:10px 14px 10px 30px;border-left:3px solid #ca3039;background:#d732381c}
    button.jump{background:transparent;color:inherit;text-decoration:underline;text-align:left;padding:4px 0}
`;
