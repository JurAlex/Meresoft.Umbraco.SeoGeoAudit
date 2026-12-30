import { priorityBar, label, compareIssues, issueCounts } from './priorities.js';
import { breakdown, resolution } from './resolution.js';
import { t, num, checkTitle } from './localization.js';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { UMB_AUTH_CONTEXT } from '@umbraco-cms/backoffice/auth';
import { UMB_DOCUMENT_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/document';
import { UMB_VARIANT_CONTEXT } from '@umbraco-cms/backoffice/variant';
import { css, customElement, html, nothing, property, state } from '@umbraco-cms/backoffice/external/lit';
import { Ignoring, ignoreStyles } from './ignore.js';
import { AuditApi, localDate, unavailable, type ResultDto, type ScoreDto } from './audit-api.js';

const root = '/umbraco/management/api/v1';

@customElement('seogeoaudit-document-widget')
export default class DocumentWidgetElement extends UmbLitElement {
    @property({ type: Number, attribute: 'document-id' }) accessor documentId: number | undefined;
    @property() accessor culture = '';
    @state() private accessor workspaceKey = '';
    @state() private accessor variant = '';

    private readonly token = async () => (await this.getContext(UMB_AUTH_CONTEXT))?.getLatestToken() ?? '';
    private readonly ignoring = new Ignoring(new AuditApi(this.token), () => this.requestUpdate());
    private audits: { id: string; startedAtUtc: string }[] = [];
    private selectedRun = '';
    private request?: AbortController;
    private score?: ScoreDto & { profile?: string | null; status?: string | null };
    private priority = '';
    private rows: ResultDto[] = [];
    private busy = false;
    private pending = false;
    private cancelling = false;
    private mode: 'Quick' | 'Complete' = 'Complete';
    private running = '';
    private progress?: { processed: number; planned: number; canCancel: boolean } | null;
    private error = '';

    constructor() {
        super();
        this.consumeContext(UMB_DOCUMENT_WORKSPACE_CONTEXT, ctx => {
            if (ctx) this.observe(ctx.unique, key => this.workspaceKey = key ?? '', 'document');
        });
        this.consumeContext(UMB_VARIANT_CONTEXT, ctx => {
            if (ctx) this.observe(ctx.culture, value => this.variant = value ?? '', 'culture');
        });
    }

    override connectedCallback() {
        super.connectedCallback();
        if (this.hasUpdated) void this.load();
    }

    override disconnectedCallback() {
        this.request?.abort();
        super.disconnectedCallback();
    }

    protected override updated(changed: Map<PropertyKey, unknown>) {
        if (this.isConnected && ['documentId', 'culture', 'workspaceKey', 'variant'].some(k => changed.has(k)))
            void this.load();
    }

    private get identity() { return this.documentId || this.workspaceKey; }
    private get language() { return this.culture || this.variant; }

    private async send(path: string, method: 'GET' | 'POST', signal: AbortSignal) {
        const token = await this.token();
        if (!token) throw new Error(t('Sign in to the backoffice to continue.'));
        const response = await fetch(root + path, {
            method, signal, cache: 'no-store', headers: { Authorization: 'Bearer ' + token }
        });
        // The audit ended before the cancellation arrived. The next poll shows its result.
        if (response.status === 409 && path.endsWith('/cancel')) return null;
        if (response.status === 409) throw new Error(t('Site audit already running.'));
        if (!response.ok) {
            if (response.status === 401) throw new Error(t('Session expired. Sign in again.'));
            if (response.status === 403) throw new Error(t('Access to this document is restricted.'));
            if (path.startsWith('/seogeoaudit/page/') && [404, 405].includes(response.status))
                throw new Error(t('Page audit is unavailable for this document on this server.'));
            throw new Error(await unavailable(response) ?? 'Request failed (HTTP ' + response.status + ').');
        }
        return response.json();
    }

    private async load(action: 'latest' | 'audit' = 'latest', resultId = '') {
        this.request?.abort();
        const { signal } = this.request = new AbortController();
        this.error = '';
        this.pending = this.cancelling = false;
        this.progress = undefined;
        if (action === 'latest') { this.selectedRun = resultId; if (!resultId) this.audits = []; }
        if (action === 'latest') { this.rows = []; this.score = undefined; }
        this.busy = !!this.identity;
        this.requestUpdate();
        if (!this.identity) return;
        try {
            const query = new URLSearchParams({ culture: this.language, mode: this.mode });
            const path = '/seogeoaudit/page/' + encodeURIComponent(this.identity);
            if (action === 'audit') {
                const started = await this.send(path + '?' + query + '&background=true', 'POST', signal);
                this.priority = '';
                query.set('runId', started.runId);
            } else if (resultId) query.set('runId', resultId);
            let result = await this.send(path + '?' + query, 'GET', signal);
            // Reopened while an audit of this page is running: follow it.
            if (!signal.aborted && action === 'latest' && !resultId && result.runningRunId) {
                query.set('runId', result.runningRunId);
                result = await this.send(path + '?' + query, 'GET', signal);
            }
            while (!signal.aborted) {
                this.pending = result.status === 'Running';
                this.progress = result.progress;
                this.running = query.get('runId') ?? '';
                this.score = result;
                if (action === 'latest') this.priority = '';
                this.rows = result.results;
                this.audits = result.history;
                this.selectedRun = this.rows[0]?.auditRunId ?? '';
                if (result.status === 'Failed') this.error = t('The audit did not finish. These results are incomplete.');
                if (result.status === 'Cancelled') this.error = t('Audit cancelled. Partial results retained.');
                if (!this.pending) break;
                this.busy = false;
                this.requestUpdate();
                await new Promise(resolve => setTimeout(resolve, 2000));
                if (!signal.aborted) result = await this.send(path + '?' + query, 'GET', signal);
            }
        } catch (error) {
            if (!signal.aborted) { this.error = (error as Error).message; this.pending = false; }
        } finally {
            if (!signal.aborted) {
                this.busy = false;
                this.requestUpdate();
            }
        }
    }

    private async cancel() {
        const signal = this.request?.signal;
        if (!signal || !this.running) return;
        this.cancelling = true;
        this.error = '';
        this.requestUpdate();
        try {
            await this.send('/seogeoaudit/runs/' + encodeURIComponent(this.running) + '/cancel', 'POST', signal);
        } catch (error) {
            if (signal.aborted) return;
            this.cancelling = false;
            this.error = (error as Error).message;
            this.requestUpdate();
        }
    }

    private renderProgress() {
        const p = this.progress;
        // Without numbers, for example when another server runs the audit, the bar only shows activity.
        return html`<div class="progress">
            ${p?.planned ? html`<progress aria-label=${t('Audit progress')} max=${p.planned} value=${p.processed}></progress>
                <span>${t('{0} of {1} checks done', p.processed, p.planned)}</span>`
                : html`<progress aria-label=${t('Audit progress')}></progress>`}
            ${p?.canCancel || this.cancelling ? html`<button ?disabled=${this.cancelling} @click=${this.cancel}>
                ${this.cancelling ? t('Cancelling…') : t('Cancel audit')}</button>` : nothing}
        </div>`;
    }

    override render() {
        const complete = !this.pending && !['Failed', 'Cancelled'].includes(this.score?.status ?? '');
        const score = this.score?.hasScore ? this.score.healthScore : null;
        const issues = this.rows.filter(r => r.status === 'Failed' || r.status === 'Error').sort(compareIssues);
        return html`
            <header>
                ${this.pending ? nothing : score === null ? html`<strong>${t('No data')}</strong>` : html`<svg viewBox="0 0 80 80" width="80" role="img" aria-label=${t('Health score')}>
                    <circle cx="40" cy="40" r="34" stroke="#dedfe5"/>
                    <circle cx="40" cy="40" r="34" pathLength="100" transform="rotate(-90 40 40)"
                        stroke=${(score ?? 0) < 50 ? '#c13943' : score! < 80 ? '#d17b00' : '#168351'}
                        stroke-dasharray="${score ?? 0} 100"/>
                    <text x="40" y="46" text-anchor="middle">${score == null ? '—' : num(score)}</text>
                </svg>`}
                <label>${t('Audit mode')} <select .value=${this.mode} ?disabled=${this.busy || this.pending}
                    @change=${(event: Event) => {
                        this.mode = (event.target as HTMLSelectElement).value === 'Quick' ? 'Quick' : 'Complete';
                        void this.load();
                    }}>
                    <option value="Complete">${t('Complete')}</option>
                    <option value="Quick">${t('Quick')}</option>
                </select></label>
                <h2>${t('Page health')}</h2>
                ${this.score && complete ? html`<span>${t('Coverage')} ${num(this.score.coverage)}%${this.score.profile ? ' · ' + t('Profile') + ' ' + this.score.profile : ''}</span>` : nothing}
                <button ?disabled=${this.busy || this.pending || !this.identity} @click=${() => this.load('audit')}>${t('Audit this page')}</button>
            </header>
            ${this.audits.length ? html`<label>${t('Page history')} <select ?disabled=${this.busy} @change=${(e: Event) =>
                this.load('latest', (e.target as HTMLSelectElement).value)}>
                ${this.selectedRun && !this.audits.some(a => a.id === this.selectedRun)
                    ? html`<option value=${this.selectedRun} .selected=${true}>${t('Unfinished audit')}</option>` : nothing}
                ${this.audits.map(a => html`<option value=${a.id} .selected=${a.id === this.selectedRun}>${localDate(a.startedAtUtc)}</option>`)}
            </select></label>` : nothing}
            ${this.error ? html`<p role="alert">${this.error}</p>` : nothing}
            ${this.pending ? this.renderProgress() : nothing}
            ${this.busy ? html`<p role="status">${t('Working…')}</p>` : this.pending && this.mode === 'Quick' ? html`<p role="status">${t('Working…')}</p>` : this.pending
                ? html`<p role="status">${t('Page results are ready. Checks of links, the whole sitemap and PageSpeed Insights are still running. The score appears when they finish.')}</p>` : !issues.length
                ? html`<p>${this.rows.length ? t('No issues found.') : t('No results for this page in the latest completed audit.')}</p>` : nothing}
            ${this.rows.some(r => r.status === 'Ignored') ? html`<details><summary>${t('Ignored failures')}</summary>
                ${this.rows.filter(r => r.status === 'Ignored').map(r => html`<p>${r.checkId} · ${r.message}</p>`)}</details>` : nothing}
            ${this.rows.length ? priorityBar(issueCounts(issues),this.priority,key => { this.priority = key; this.requestUpdate(); }) : nothing}
            ${this.rows.length ? ['Umbraco','Developer','Recommendation','Error'].map(group => {
                const rows = issues.filter(r => (r.priority === 'R' ? 'Recommendation' : r.resolutionTarget || r.status) === group &&
                    (!this.priority || (r.priority || r.status) === this.priority));
                return html`<section data-group=${group}>
                    <h3>${group === 'Umbraco' ? 'Fix in Umbraco' : group === 'Error' ? 'Check errors' : group === 'Recommendation' ? 'Recommendations' : group} · ${rows.length}</h3>
                    ${group === 'Error' || group === 'Recommendation' ? nothing : breakdown(issueCounts(rows))}
                    ${rows.map(row => html`<article><details><summary>${row.diagnostic ? t('CMS diagnostic') : row.priority === 'R' ? label('R') : label(row.priority) + ' ' + t(row.severity)} · ${checkTitle(row.checkId)}</summary>
                        <code>${row.checkId}</code><p>${row.message}</p>${resolution(row)}${this.ignoring.form(row)}</details></article>`)}
                </section>`;
            }) : nothing}
        `;
    }

    static override styles = css`${ignoreStyles}
        :host{overflow-wrap:anywhere}button,select{max-width:100%;white-space:normal}header,footer{flex-wrap:wrap}
        :host{display:block;padding:24px;background:var(--uui-color-surface,white)}
        header,article{display:flex;align-items:center;gap:16px;flex-wrap:wrap}
        article{border-top:1px solid var(--uui-color-border,#ddd);padding:14px 0;overflow-wrap:anywhere}
        circle{fill:none;stroke-width:7}text{fill:currentColor;font-weight:bold}
        button{margin-left:auto;background:var(--uui-color-interactive,#3544b1);color:white;border:0;border-radius:4px;padding:10px 16px;cursor:pointer}
        .progress{display:flex;align-items:center;gap:12px;flex-wrap:wrap;margin-top:16px}
        .progress progress{flex:1 1 200px;height:12px;accent-color:#128253;animation:active 1.6s ease-in-out infinite}
        .progress button{margin-left:0}
        @keyframes active{50%{opacity:.55}}
        @media (prefers-reduced-motion:reduce){.progress progress{animation:none}}
        button:disabled{opacity:.55;cursor:default}[role=alert]{color:#b32632}
    `;
}
