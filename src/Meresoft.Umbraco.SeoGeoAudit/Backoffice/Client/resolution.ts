import { html, nothing } from '@umbraco-cms/backoffice/external/lit';
import type { ResultDto } from './audit-api.js';
import { checkTitle, t } from './localization.js';
import { label } from './priorities.js';

export function breakdown(counts?: number[]) {
    return counts ? html`<p>P1 High · ${counts[0]} / P2 Medium · ${counts[1]} / P3 Low · ${counts[2]}${counts[4] ? ' / Recommendations · ' + counts[4] : ''}</p>` : nothing;
}

/** Elements of the page behind one finding. The server stores at most 50 of them. */
export function violations(row: ResultDto) {
    if (!row.detailsJson?.startsWith('{"violations":')) return nothing;
    let list: { total: number; complete: boolean; items: { target: string; note?: string | null }[] };
    try { list = JSON.parse(row.detailsJson).violations; } catch { return nothing; }
    if (!list?.items?.length) return nothing;
    const total = list.complete ? String(list.total) : t('at least {0}', list.total);
    return html`<div class="violations"><b>${t('Affected elements')} · ${total}</b>
        <ul>${list.items.map(item => html`<li><span><code>${item.target || t('no address')}</code>${item.note ? ' · ' + item.note : ''}</span></li>`)}</ul>
        ${list.total > list.items.length ? html`<p>${t('The first {0} are listed.', list.items.length)}</p>` : nothing}
    </div>`;
}

// Umbraco renders the property marker inside nested workspace shadow roots.
function locateField(event: MouseEvent, alias: string) {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button !== 0) return;
    const path = (event.currentTarget as HTMLAnchorElement).pathname;
    const selector = '[data-mark="property:' + CSS.escape(alias) + '"]';
    function find(root: Document | ShadowRoot): HTMLElement | null {
        const match = root.querySelector<HTMLElement>(selector);
        if (match?.getClientRects().length) return match;
        for (const element of root.querySelectorAll('*')) {
            if (!element.shadowRoot) continue;
            const field = find(element.shadowRoot);
            if (field) return field;
        }
        return null;
    }
    let attempts = 0;
    const timer = window.setInterval(() => {
        if (++attempts >= 20) window.clearInterval(timer);
        if (location.pathname !== path) return;
        const field = find(document);
        if (!field) return;
        window.clearInterval(timer);
        field.scrollIntoView({ block: 'center' });
        field.animate([{ outline: '3px solid #2478b8' }, { outline: '3px solid transparent' }], 2200);
    }, 250);
}

export function resolution(row: ResultDto) {
    const id = row.checkId;
    if (row.status === 'Error') return html`<p>Check execution failed. Review diagnostics and retry.</p>`;
    if (row.status !== 'Failed') return nothing;
    const known = checkTitle(id) !== id;
    const title = known ? checkTitle(id) : 'Historical check';
    const expected = known ? t(id + '.Recommendation') : 'Review the original check definition and verify the current implementation.';
    if (row.resolutionTarget === 'Umbraco') return html`<div>
        ${violations(row)}
        <b>Recommendation · ${title} · Document #${row.documentId}${row.culture ? " · " + row.culture : ""}</b>
        ${row.editorField && row.documentKey && row.editorVariant ? html`<a
            href=${'/umbraco/section/content/workspace/document/edit/' + encodeURIComponent(row.documentKey) + '/' +
                encodeURIComponent(row.editorVariant) + '/view/content'}
            @click=${(event: MouseEvent) => locateField(event, row.editorField!)}>${t('Open field')} · ${row.editorField}</a>` : nothing}
        ${row.editorField ? html`<ol><li>Open this document${row.culture ? ' and select ' + row.culture : ''}.</li>
            <li>Edit <code>${row.editorField}</code>. ${expected}</li>
            <li>Publish and repeat the audit. Confirm that this check passes.</li></ol>`
            : html`<p>Ask an authorized editor to review the mapped field.</p>`}
    </div>`;
    const description = known ? t(id + '.Description') : 'The original rule is unavailable.';
    const verify = known ? 'Repeat the audit in the same scope and confirm that this check passes.' :
        'Confirm the equivalent active check or verify manually.';
    // Only catalog strings and a fixed priority label can enter the clipboard.
    const copy = async (event: Event) => {
        const button = event.currentTarget as HTMLButtonElement;
        const task = [label(row.priority), title, known ? id : '', description,
            'Observed: check failed. Review the affected resource in the authorized report.',
            'Expected: ' + expected, 'Verify: ' + verify].filter(Boolean).join('\n');
        try {
            await navigator.clipboard.writeText(task);
            button.textContent = 'Copied';
        } catch { button.textContent = 'Copy failed · Retry'; }
    };
    return html`<div>
        <b>Developer diagnosis required · ${title}</b><p>${description}</p>
        <p>Resource · ${row.pageUrl || 'Installation'}</p>
        <p>Observed · ${row.message || 'Check failed'}</p>
        ${violations(row)}
        <p>Expected / Recommendation · ${expected}</p>
        <p>Verify · ${verify}</p>
        <button @click=${copy}>Copy task</button>
        <small>Excludes URLs, document data and original messages.</small>
    </div>`;
}
