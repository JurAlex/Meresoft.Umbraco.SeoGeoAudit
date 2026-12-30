import { html, nothing } from '@umbraco-cms/backoffice/external/lit';
import type { Blocker, ResultDto } from './audit-api.js';
import { num, t } from './localization.js';

export const priorities = ['P1', 'P2', 'P3'];
// Same order as the counts returned by the server.
const groups = [...priorities, 'Error', 'R'];
export function label(key?: string) {
    return ({ P1: 'P1 High', P2: 'P2 Medium', P3: 'P3 Low', Error: 'Check errors', R: 'Recommendation' } as Record<string,string>)[key || ''] || '';
}

export function priorityBar(counts: number[], selected: string, change: (key:string) => void) {
    return html`<section aria-label="Issue priorities">
        <p>P1 High · Fix first / P2 Medium · Schedule a fix / P3 Low · Consider improving / Recommendation · Optional, does not affect the score</p>
        <div class="priorities">${groups.map((key,i) => html`
            <button class="badge" data-level=${key} aria-pressed=${selected === key}
                @click=${() => change(selected === key ? '' : key)}>${label(key)} · ${counts[i] ?? 0}</button>`)}</div>
    </section>`;
}

export function issueCounts(rows: ResultDto[]) {
    return groups.map(key => rows.filter(r => (r.priority || r.status) === key).length);
}

export function compareIssues(a: ResultDto, b: ResultDto) {
    return (a.priority || 'Z').localeCompare(b.priority || 'Z') || a.checkId.localeCompare(b.checkId) || a.id.localeCompare(b.id);
}

export function limits(blockers: Blocker[] | undefined, capped: boolean | undefined, site: (id: number) => string) {
    return blockers?.length ? html`<ul class="limits" role="alert">${blockers.map(b => html`<li>
        <b>${site(b.siteId)}</b> · ${b.possible ? t('Possible blocker') + ' · ' : ''}${t('blocker.' + b.reason)}
        ${b.possible ? b.evidenceGap : t(capped ? 'Score limited to {0}%.' : 'Score of this site limited to {0}%.', num(b.cap))}</li>`)}</ul>` : nothing;
}
