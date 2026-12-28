import { html } from '@umbraco-cms/backoffice/external/lit';
import type { ResultDto } from './audit-api.js';

export const priorities = ['P1', 'P2', 'P3'];
export function label(key?: string) {
    return ({ P1: 'P1 High', P2: 'P2 Medium', P3: 'P3 Low', Error: 'Check errors' } as Record<string,string>)[key || ''] || '';
}

export function priorityBar(counts: number[], selected: string, change: (key:string) => void) {
    return html`<section aria-label="Issue priorities">
        <p>P1 High · Fix first / P2 Medium · Schedule a fix / P3 Low · Consider improving</p>
        <div class="priorities">${[...priorities,'Error'].map((key,i) => html`
            <button class="badge" data-level=${key} aria-pressed=${selected === key}
                @click=${() => change(selected === key ? '' : key)}>${label(key)} · ${counts[i]}</button>`)}</div>
    </section>`;
}

export function issueCounts(rows: ResultDto[]) {
    return [...priorities,'Error'].map(key => rows.filter(r => (r.priority || r.status) === key).length);
}

export function compareIssues(a: ResultDto, b: ResultDto) {
    return (a.priority || 'Z').localeCompare(b.priority || 'Z') || a.checkId.localeCompare(b.checkId) || a.id.localeCompare(b.id);
}
