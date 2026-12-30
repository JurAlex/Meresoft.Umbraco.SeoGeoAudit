import { css, html, nothing } from '@umbraco-cms/backoffice/external/lit';
import { localDate, type AuditApi, type IgnoredDto, type ResultDto } from './audit-api.js';
import { checkTitle, t } from './localization.js';

const reach = { Page: 'This page', DocumentType: 'All pages of this document type', Site: 'The whole site' };

/** Accepts findings and lists the accepted ones. */
export class Ignoring {
    private open = '';
    private status = '';
    private failed = false;
    private busy = false;
    private rules?: IgnoredDto[];
    private listError = '';

    constructor(private api: AuditApi, private update: () => void) {}

    private async save(event: SubmitEvent, row: ResultDto) {
        event.preventDefault();
        const data = new FormData(event.currentTarget as HTMLFormElement);
        this.busy = true;
        this.status = '';
        this.update();
        try {
            await this.api.request('/ignored', undefined, { runId: row.auditRunId, resultId: row.id, scope: data.get('scope'),
                reason: data.get('reason'), until: data.get('until') || null });
            this.failed = false;
            this.status = t('Ignored from the next audit. This report stays as it is.');
            if (this.rules) await this.load();
        } catch (e) {
            this.failed = true;
            this.status = (e as Error).message;
        } finally { this.busy = false; this.update(); }
    }

    form(row: ResultDto) {
        if (!row.ignoreScopes?.length) return nothing;
        if (this.open !== row.id) return html`<button type="button" @click=${() => { this.open = row.id; this.status = ''; this.update(); }}>${t('Ignore this finding')}</button>`;
        if (this.status && !this.failed) return html`<p role="status">${this.status}</p>`;
        return html`<form class="ignore" @submit=${(e: SubmitEvent) => this.save(e, row)}>
            <label>${t('Ignore for')}<select name="scope">${row.ignoreScopes.map(scope => html`<option value=${scope}>${t(reach[scope])}</option>`)}</select></label>
            <label>${t('Reason')}<input name="reason" required maxlength="500"></label>
            <label>${t('Until (optional)')}<input name="until" type="date" min=${new Date().toISOString().slice(0, 10)}></label>
            <button ?disabled=${this.busy}>${t('Ignore')}</button>
            <button type="button" ?disabled=${this.busy} @click=${() => { this.open = ''; this.update(); }}>${t('Cancel')}</button>
            ${this.status ? html`<p role="alert">${this.status}</p>` : nothing}
        </form>`;
    }

    private async load() {
        this.listError = '';
        try { this.rules = await this.api.request<IgnoredDto[]>('/ignored'); }
        catch (e) { this.listError = (e as Error).message; }
        this.update();
    }

    private async remove(rule: IgnoredDto) {
        this.busy = true;
        this.listError = '';
        this.update();
        try {
            await this.api.request('/ignored/' + rule.id, undefined, undefined, 'DELETE');
            this.rules = this.rules?.filter(r => r !== rule);
        } catch (e) { this.listError = (e as Error).message; }
        finally { this.busy = false; this.update(); }
    }

    list(siteName: (id: number) => string) {
        return html`<section class="ignored"><details @toggle=${(e: Event) => { if ((e.target as HTMLDetailsElement).open) void this.load(); }}>
            <summary>${t('Ignored findings')}${this.rules ? ' · ' + this.rules.length : ''}</summary>
            ${this.listError ? html`<p role="alert">${this.listError}</p>` : !this.rules ? html`<p role="status">${t('Working…')}</p>`
                : !this.rules.length ? html`<p>${t('Nothing is ignored. Open a failed finding to ignore it.')}</p>` : nothing}
            ${this.rules?.length ? html`<ul>${this.rules.map(rule => html`<li>
                <span><strong>${checkTitle(rule.checkId)}</strong> · ${rule.documentId ? html`${t('page')} ${rule.documentKey
                        ? html`<a href=${'/umbraco/section/content/workspace/document/edit/' + rule.documentKey}>${rule.documentName || '#' + rule.documentId}</a>` : '#' + rule.documentId}`
                    : rule.documentType ? t('document type {0}', rule.documentType) : t('the whole site')} · ${siteName(rule.siteId)}<br>
                ${rule.reason}${rule.restoredAtUtc ? html` · ${t('Restored')} ${localDate(rule.restoredAtUtc)} (#${rule.restoredByUserId})` : nothing}<br><small>${rule.createdBy} · ${localDate(rule.createdAtUtc)}${rule.expiresAtUtc
                    ? ' · ' + t(rule.expired ? 'expired {0}' : 'until {0}', localDate(rule.expiresAtUtc)) : ''}</small></span>
                ${rule.canRemove ? html`<button type="button" ?disabled=${this.busy} aria-label=${t('Stop ignoring {0}', checkTitle(rule.checkId))} @click=${() => this.remove(rule)}>${t('Stop ignoring')}</button>` : nothing}
            </li>`)}</ul>` : nothing}
        </details></section>`;
    }
}

export const ignoreStyles = css`
    .ignore{display:flex;flex-wrap:wrap;gap:12px;align-items:end;margin-top:12px}
    .ignore label{display:grid;gap:5px;font-weight:600;flex:1 1 180px;min-width:0}
    .ignore input,.ignore select{width:100%;min-width:0;box-sizing:border-box;font:inherit;padding:9px;border:1px solid #8796af;border-radius:6px}
    .ignore p{flex-basis:100%;margin:0}
    .ignored{grid-column:1/-1}.ignored summary{cursor:pointer;font-weight:600}
    .ignored ul{list-style:none;padding:0}.ignored li{display:flex;justify-content:space-between;align-items:start;gap:16px;padding:12px 0;border-top:1px solid #8796af44}
`;
