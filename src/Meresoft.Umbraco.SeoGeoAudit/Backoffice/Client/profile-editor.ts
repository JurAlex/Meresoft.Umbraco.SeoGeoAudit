import { css, html, keyed, nothing } from '@umbraco-cms/backoffice/external/lit';
import type { AuditApi } from './audit-api.js';
import { checkTitle, t } from './localization.js';

export interface Profile {
    name: string; revision?: string; exclude: string[]; thresholds: Record<string, number>; severities: Record<string, string>;
    source: 'Supplied' | 'Configuration' | 'Settings'; removable: boolean;
}
export interface Profiles {
    types: string[]; profiles: Profile[]; file: Record<string, string>; saved: Record<string, string>;
    checks: { id: string; severity: string }[]; thresholds: Record<string, number>;
}

const excluded = '-';
const severities = ['Critical', 'Warning', 'Info', 'Recommendation'];
const sources = { Supplied: 'Supplied with the plugin', Configuration: 'From the configuration file', Settings: 'Changed in Settings' };

/** Creates, changes and restores audit profiles. */
export class ProfileEditor {
    private name = '';
    private draft = 0;
    private status = '';
    private failed = false;
    private busy = false;

    constructor(private api: AuditApi, private update: () => void, private reload: () => Promise<void>) {}

    private async run(done: string, action: () => Promise<string>) {
        this.busy = true;
        this.status = '';
        this.update();
        try {
            this.name = await action();
            await this.reload();
            this.failed = false;
            this.status = done;
        } catch (e) {
            this.failed = true;
            this.status = (e as Error).message;
        } finally { this.busy = false; this.update(); }
    }

    private save(event: SubmitEvent, data: Profiles) {
        event.preventDefault();
        const form = new FormData(event.currentTarget as HTMLFormElement);
        const copy = String(form.get('copy') ?? '').trim();
        const name = copy || this.name || String(form.get('name')).trim();
        if ((copy || !this.name) && data.profiles.some(p => p.name.toLowerCase() === name.toLowerCase())) {
            this.failed = true;
            this.status = t('Choose a unique profile name.');
            this.update();
            return;
        }
        const revision = copy ? undefined : data.profiles.find(p => p.name === this.name)?.revision;
        const exclude: string[] = [], levels: Record<string, string> = {}, thresholds: Record<string, number> = {};
        for (const { id } of data.checks) {
            const value = String(form.get('check:' + id));
            if (value === excluded) exclude.push(id);
            else if (value) levels[id] = value;
        }
        for (const key of Object.keys(data.thresholds)) {
            const value = String(form.get('limit:' + key));
            if (value) thresholds[key] = Number(value);
        }
        void this.run(t('Profile saved. It applies to the next audit.'), async () => {
            await this.api.request('/settings/profiles/definitions/' + encodeURIComponent(name) + (revision ? "?revision=" + revision : ""), undefined,
                { exclude, thresholds, severities: levels }, 'PUT');
            return name;
        });
    }

    private reset(profile: Profile) {
        void this.run(t(profile.removable ? 'Profile deleted.' : 'Original profile restored.'), async () => {
            await this.api.request('/settings/profiles/definitions/' + encodeURIComponent(profile.name) + (profile.revision ? "?revision=" + profile.revision : ""), undefined, undefined, 'DELETE');
            return profile.removable ? '' : profile.name;
        });
    }

    render(data: Profiles, label: (key: string) => string) {
        const profile = data.profiles.find(p => p.name.toLowerCase() === this.name.toLowerCase());
        const find = <T>(values: Record<string, T> | undefined, key: string) =>
            Object.entries(values ?? {}).find(([name]) => name.toLowerCase() === key.toLowerCase())?.[1];
        const setting = (id: string) => profile?.exclude.some(e => e.toLowerCase() === id.toLowerCase()) ? excluded : find(profile?.severities, id) ?? '';
        const changed = data.checks.filter(c => setting(c.id)).length;
        return keyed(this.name + ":" + this.draft, html`<form @submit=${(e: SubmitEvent) => this.save(e, data)}><fieldset ?disabled=${this.busy}>
            <legend>${t('Edit profiles')}</legend>
            <label>${t('Profile to edit')}<select @change=${(e: Event) => { this.name = (e.target as HTMLSelectElement).value; this.status = ''; this.update(); }}>
                <option value="" .selected=${!profile}>${t('New profile')}</option>
                ${data.profiles.map(p => html`<option value=${p.name} .selected=${p === profile}>${p.name}</option>`)}
            </select></label>
            ${profile ? html`<p>${t(sources[profile.source])}</p>
                <label>${t('Save a copy as')}<input name="copy" maxlength="50" pattern="[A-Za-z0-9_\\-]+"></label>`
                : html`<label>${t('Name')}<input name="name" required maxlength="50" pattern="[A-Za-z0-9_\\-]+" title=${t('Letters, digits, hyphens and underscores')}></label>`}
            <details><summary>${t('Limits')} · ${Object.keys(profile?.thresholds ?? {}).length}</summary>
                <p>${t('An empty field uses the value of the site.')}</p>
                <div class="grid">${Object.entries(data.thresholds).map(([key, value]) => html`<label>${label(key)}
                    <input type="number" min="0" step="1" name=${'limit:' + key} placeholder=${value} .value=${String(find(profile?.thresholds, key) ?? '')}></label>`)}</div>
            </details>
            <details><summary>${t('Checks')} · ${t('{0} changed', changed)}</summary>
                <div class="grid">${data.checks.map(check => html`<label title=${check.id}>${checkTitle(check.id)}<select name=${'check:' + check.id}>
                    <option value="" .selected=${!setting(check.id)}>${t('Unchanged · {0}', t(check.severity))}</option>
                    <option value=${excluded} .selected=${setting(check.id) === excluded}>${t('Does not apply')}</option>
                    ${severities.map(level => html`<option value=${level} .selected=${setting(check.id) === level}>${t(level)}</option>`)}
                </select></label>`)}</div>
            </details>
            <div class="actions"><button>${t(profile ? 'Save changes' : 'Create profile')}</button>
                <button type="button" @click=${() => { this.name = ''; this.status = ''; this.draft++; this.update(); }}>${t('Reset draft')}</button>
                ${profile?.source === 'Settings' ? html`<button type="button" @click=${() => this.reset(profile)}>${t(profile.removable ? 'Delete profile' : 'Restore original')}</button>` : nothing}</div>
            <p role=${this.failed ? 'alert' : 'status'}>${this.status}</p>
        </fieldset></form>`);
    }
}

export const profileStyles = css`
    details{grid-column:1/-1}summary{cursor:pointer;font-weight:600}
    .grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,260px),1fr));gap:12px;margin-top:12px}
    .actions{display:flex;flex-wrap:wrap;gap:12px;grid-column:1/-1}
`;
