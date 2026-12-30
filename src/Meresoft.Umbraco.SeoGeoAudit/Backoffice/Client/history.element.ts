import { LatestSiteAudit, reportStyles } from './latest-site-audit.js';
import { t, num } from './localization.js';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { UMB_AUTH_CONTEXT } from '@umbraco-cms/backoffice/auth';
import { css, customElement, html, nothing } from '@umbraco-cms/backoffice/external/lit';
import { AuditApi, localDate, type RunDto, type RunStatus } from './audit-api.js';

interface HistorySite { id: number; name: string; rootIds: number[] }

@customElement('seogeoaudit-history')
export default class HistoryElement extends UmbLitElement {
    private readonly api = new AuditApi(async () => (await this.getContext(UMB_AUTH_CONTEXT))?.getLatestToken() ?? '');
    private request?: AbortController;
    private detailRequest?: AbortController;
    private rows: RunDto[] = [];
    private page = 1;
    private total = 0;
    private sites?: HistorySite[];
    private siteId?: number;
    private status?: RunStatus;
    private from = '';
    private to = '';
    private busy = true;
    private error = '';
    private selected?: RunDto;
    private report?: LatestSiteAudit;
    private baseline?: RunDto;
    private diff?: { configurationWarning?: 'Unknown' | 'Different'; differentScopes: boolean; differentScoreVersions: boolean; newIssues: number; resolvedIssues: number; persistentIssues: number; unverified: number; outOfScope: number; notApplicable: number; withoutBaseline: number };
    private detailError = '';

    override connectedCallback() {
        super.connectedCallback();
        void this.load();
    }

    override disconnectedCallback() {
        this.request?.abort();
        this.report?.dispose();
        this.detailRequest?.abort();
        super.disconnectedCallback();
    }

    private async load(page = 1) {
        this.request?.abort();
        const { signal } = this.request = new AbortController();
        this.busy = true;
        this.error = '';
        this.requestUpdate();
        try {
            if (this.from && this.to && this.from > this.to)
                throw new Error(t('The start date must be on or before the end date.'));
            if (!this.sites) {
                const scope = await this.api.request<{ sites: HistorySite[] }>('/runs/scope', signal);
                if (signal.aborted) return;
                this.sites = scope.sites;
            }
            const data = await this.api.runs({
                siteId: this.siteId,
                page, pageSize: 20, status: this.status,
                from: this.from ? new Date(this.from + 'T00:00:00').toISOString() : undefined,
                to: this.to ? new Date(this.to + 'T23:59:59.999').toISOString() : undefined,
            }, signal);
            if (signal.aborted) return;
            this.rows = data.items;
            this.total = data.total;
            this.page = page;
        } catch (error) {
            if (signal.aborted) return;
            this.error = error instanceof Error ? error.message : t('Unable to load history.');
        } finally {
            if (!signal.aborted) {
                this.busy = false;
                this.requestUpdate();
            }
        }
    }

    private async details(row: RunDto) {
        this.diff = undefined;
        this.report?.dispose();
        this.detailRequest?.abort();
        const { signal } = this.detailRequest = new AbortController();
        this.selected = row;
        this.report = undefined;
        this.detailError = '';
        this.requestUpdate();
        await this.updateComplete;
        if (signal.aborted) return;
        const dialog = this.renderRoot.querySelector('dialog');
        if (dialog && !dialog.open) dialog.showModal();
        try {
            const [run, diff] = await Promise.all([
                this.api.run(row.id, signal),
                this.baseline && this.baseline.id !== row.id
                    ? this.api.request<typeof this.diff>('/runs/' + row.id + '/diff/' + this.baseline.id, signal)
                    : undefined
            ]);
            if (signal.aborted) return;
            this.selected = run;
            this.report = new LatestSiteAudit(this.api, () => this.requestUpdate(), run, 0, '',
                id => this.sites?.find(s => s.id === id || s.rootIds.includes(id))?.name ?? String(id),
                { categories: ['Technical','OnPage','Content','Schema','Performance','Geo','Umbraco'] }, [], true);
            void this.report.load();
            this.diff = diff;
        } catch (error) {
            if (!signal.aborted) this.detailError = error instanceof Error ? error.message : t('Unable to load details.');
        } finally {
            if (!signal.aborted) this.requestUpdate();
        }
    }

    private modal(run: RunDto) {
        return html`<dialog aria-labelledby="audit-title" @close=${() => { this.report?.dispose(); this.detailRequest?.abort(); }}>
            <header><h2 id="audit-title">${t('Audit details')}</h2><form method="dialog"><button>${t('Close')}</button></form></header>
            <p>${localDate(run.startedAtUtc)} · ${t(run.trigger)} · ${t(run.status)}</p>
            <p>${t('Health')} v${run.scoreVersion} · ${run.hasScore ? num(run.healthScore) + '%' : t('No data')} · ${t('Coverage')} ${num(run.coverage)}% · ${run.passedChecks} ${t('passed')} · ${run.failedChecks} ${t('failed')} · ${run.totalChecks} ${t('total')}</p>
            <small>${t('Run')} ${run.id}</small>
            ${run.errorMessage ? html`<p role="alert">${run.errorMessage}</p>` : nothing}
            <p>${t('Site')} ${run.siteId ? this.sites?.find(s => s.id === run.siteId || s.rootIds?.includes(run.siteId!))?.name ?? run.siteId : this.sites?.length === 1 ? this.sites[0].name : t('All sites')} · ${run.culture || t('All languages')}</p>
            ${this.diff ? html`<h3>${t('Compared with')} ${localDate(this.baseline!.startedAtUtc)}</h3>
                ${this.diff.differentScopes ? html`<p role="alert">${t('Different scopes or incomplete runs. Changes are not comparable.')}</p>` : nothing}
                ${this.diff.configurationWarning ? html`<p role="alert">${this.diff.configurationWarning === 'Different'
                    ? t('Audit settings differ. Scores may not be comparable.') : t('Unknown audit configuration or score version. Scores may not be comparable.')}</p>` : ''}
                ${this.diff.differentScoreVersions ? html`<p role="alert">${t('Different score versions. Scores are not comparable.')}</p>` : nothing}
                <p>${this.diff.newIssues} ${t('regressions')} · ${this.diff.resolvedIssues} ${t('resolved')} · ${this.diff.persistentIssues} ${t('persistent')}</p>
                <p>${this.diff.withoutBaseline} ${t('without baseline')} · ${this.diff.unverified} ${t('unverified')} ·
                    ${this.diff.notApplicable} ${t('no longer applicable')} · ${this.diff.outOfScope} ${t('out of scope')}</p>` : nothing}
            ${this.detailError ? html`<p role="alert">${this.detailError}</p>`
                : this.report?.render(false) ?? html`<p role="status">${t('Loading results…')}</p>`}
        </dialog>`;
    }

    override render() {
        const pages = Math.max(1, Math.ceil(this.total / 20));
        return html`
            <h1>${t('Audit history')}</h1>
            ${this.baseline ? html`<p role="status">${t('Compare {0} with another run by opening its details.', localDate(this.baseline.startedAtUtc))}
                <button @click=${() => { this.baseline = undefined; this.requestUpdate(); }}>${t('Clear comparison')}</button></p>` : nothing}
            <section aria-label=${t('Filters')}>
                ${this.sites && this.sites.length > 1 ? html`<label>${t('Site')}<select @change=${(e: Event) => {
                    this.siteId = Number((e.target as HTMLSelectElement).value) || undefined;
                    void this.load();
                }}>
                    <option value="">${t('All sites')}</option>
                    ${this.sites.map(s => html`<option value=${s.id}>${s.name}</option>`)}
                </select></label>` : nothing}
                <label>${t('Status')}<select @change=${(e: Event) => {
                    this.status = ((e.target as HTMLSelectElement).value || undefined) as RunStatus | undefined;
                    void this.load();
                }}>
                    <option value="">${t('All statuses')}</option>
                    ${['Running', 'Completed', 'Failed', 'Cancelled'].map(s => html`<option value=${s}>${t(s)}</option>`)}
                </select></label>
                <label>${t('From')}<input type="date" .value=${this.from} @change=${(e: Event) => {
                    this.from = (e.target as HTMLInputElement).value;
                    void this.load();
                }}></label>
                <label>${t('To')}<input type="date" .value=${this.to} @change=${(e: Event) => {
                    this.to = (e.target as HTMLInputElement).value;
                    void this.load();
                }}></label>
                <button @click=${() => this.load(this.page)}>${t('Refresh')}</button>
            </section>
            ${this.error ? html`<p role="alert">${this.error}</p>` : html`
                <div class="table" aria-busy=${this.busy}>
                    <table aria-label=${t('Audit runs')}>
                        <thead><tr><th>${t('Started')}</th><th>${t('Status')}</th><th>${t('Health')}</th>
                            <th>${t('Passed / Failed')}</th><th>${t('Trigger')}</th><th>${t('Actions')}</th></tr></thead>
                        <tbody>${this.busy ? html`<tr><td colspan="6" role="status">${t('Loading audits…')}</td></tr>`
                            : !this.rows.length ? html`<tr><td colspan="6">${t('No matching audits.')}</td></tr>`
                            : this.rows.map(r => html`<tr @click=${() => this.details(r)}>
                                <td>${localDate(r.startedAtUtc)}</td><td><span class=${r.status}>${t(r.status)}</span></td>
                                <td>${r.status === 'Completed' ? html`v${r.scoreVersion} · ${r.hasScore ? num(r.healthScore) + '%' : t('No data')}` : '—'}</td>
                                <td>${r.passedChecks} / ${r.failedChecks}</td><td>${t(r.trigger)}${r.metrics?.pageMode ? ' · ' + t(r.metrics.pageMode) : ''}</td>
                                <td><button aria-label=${t('View details for {0}', localDate(r.startedAtUtc))}>${t('Details')}</button> <button @click=${(event: Event) => {
                                    event.stopPropagation(); this.baseline = r; this.requestUpdate();
                                }}>${t('Use as baseline')}</button></td>
                            </tr>`)}
                        </tbody>
                    </table>
                </div>
                <footer><small>${this.total} ${t('runs')} · ${t('Page')} ${this.page} ${t('of')} ${pages}</small>
                    <button ?disabled=${this.busy || this.page <= 1} @click=${() => this.load(this.page - 1)}>${t('Previous')}</button>
                    <button ?disabled=${this.busy || this.page >= pages} @click=${() => this.load(this.page + 1)}>${t('Next')}</button>
                </footer>`}
            ${this.selected ? this.modal(this.selected) : nothing}
        `;
    }

    static override styles = [css`
        :host{overflow-wrap:anywhere}button,select{max-width:100%;white-space:normal}header,footer{flex-wrap:wrap}
        :host {display:block;padding:clamp(16px,3vw,36px);color:var(--uui-color-text,#202b40)}
        h1,h2 {margin:0} header,section,footer {display:flex;align-items:center;gap:12px;flex-wrap:wrap}
        header {justify-content:space-between} section {align-items:end;margin:20px 0}
        footer {margin-top:16px} footer small {margin-right:auto} label {display:grid;gap:6px}
        button,input,select,.table,dialog {background:var(--uui-color-surface,white);color:inherit;
            border:1px solid var(--uui-color-border,#d6dee6);border-radius:8px;font:inherit}
        button,input,select {padding:8px 12px;min-height:38px;box-sizing:border-box}
        button,tr:has(button) {cursor:pointer} button:disabled {opacity:.5;cursor:default}
        .table {overflow:auto} table {width:100%;border-collapse:collapse;white-space:nowrap}
        td,th,article {text-align:left;padding:14px;border-bottom:1px solid var(--uui-color-border,#d6dee6)}
        tr:last-child td {border:none} tr:has(button):hover,button:enabled:hover,th {background:#6796c21a}
        span {padding:4px 9px;border-radius:20px;background:#7692ad22}
        .Completed {background:#17965b20} .Failed,[role=alert] {background:#d732381c}
        [role=alert] {padding:12px;border-left:3px solid #ca3039}
        dialog {padding:24px;width:min(860px,85vw);max-height:80vh;overflow-wrap:anywhere;box-sizing:border-box}
        dialog::backdrop {background:#10203880} article p {margin:6px 0}
    `, reportStyles];
}
