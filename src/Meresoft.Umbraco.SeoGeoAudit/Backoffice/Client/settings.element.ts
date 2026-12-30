import { checkTitle, t } from './localization.js';
import { AuditApi, localDate } from './audit-api.js';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { UMB_AUTH_CONTEXT } from '@umbraco-cms/backoffice/auth';
import { css, customElement, html, keyed, nothing } from '@umbraco-cms/backoffice/external/lit';

type Field = string | number | boolean | string[];
type Group = Record<string, Field>;
interface Settings {
    canManageSearchConsole?: boolean;
    enabled: boolean;
    thresholds: Record<string, number>;
    scope: Group;
    schedule: { enabled: boolean; cron: string };
    engine: Record<string, number>;
    storage: Record<string, number>;
    integrations: Record<string, Group> & {
    };
}

function validCron(expression: string) {
    const fields = expression.trim().split(/\s+/);
    const months = 'january february march april may june july august september october november december'.split(' ');
    const days = 'sunday monday tuesday wednesday thursday friday saturday'.split(' ');
    return fields.length === 5 && fields.every((field, i) => {
        const min = i === 2 || i === 3 ? 1 : 0;
        const max = [59, 23, 31, 12, 6][i];
        const names = i === 3 ? months : i === 4 ? days : [];
        return field.split(',').every(item => {
            const [range, step, extra] = item.split('/');
            if (extra !== undefined || (step !== undefined && (!/^\d+$/.test(step) || Number(step) < 1))) return false;
            if (range === '*') return true;
            const ends = range.split('-');
            return ends.length <= 2 && ends.every(value => /^\d+$/.test(value)
                ? Number(value) >= min && Number(value) <= max
                : value.length > 0 && names.some(name => name.startsWith(value.toLowerCase())));
        });
    });
}

function validate(options: Settings) {
    const errors: string[] = [];
    if (options.schedule.cron.length > 256 || !validCron(options.schedule.cron)) errors.push(t('Enter a valid five-field cron expression.'));
    function range(label: string, value: number, min: number, max: number) {
        if (!Number.isInteger(value) || value < min || value > max)
            errors.push(t('{0} must be between {1} and {2}.', label, min, max));
    }
    range(t('Parallelism'), options.engine.maxDegreeOfParallelism, 1, 16);
    range(t('Audit timeout'), options.engine.auditTimeoutMinutes, 5, 720);
    range(t('Check timeout'), options.engine.checkTimeoutMinutes, 1, 60);
    range(t('Retention months'), options.storage.retentionMonths, 1, 60);
    range(t('Page limit'), options.engine.maxPagesPerRun, 1, 1000000);
    range(t('PSI page limit'), Number(options.integrations.pageSpeedInsights.maxPagesPerRun), 1, 1000000);
    range(t('Cache hours'), Number(options.integrations.pageSpeedInsights.cacheHours), 0, 8760);
    const limits = options.thresholds;
    range(t('Max image size KB'), limits.maxImageSizeKb, 1, 2097151);
    range(t('Max DOM size'), limits.maxDomSize, 1, 2147483647);
    range(t('Min internal links'), limits.minInternalLinks, 0, 2147483647);
    if (limits.titleLengthMin >= limits.titleLengthMax) errors.push(t('Minimum title length must be less than the maximum.'));
    if (limits.descriptionLengthMin >= limits.descriptionLengthMax) errors.push(t('Minimum description length must be less than the maximum.'));
    if (limits.minContentWords < 50) errors.push(t('Minimum content words must be at least 50.'));
    return errors;
}

function label(key: string) {
    return t(key.replace(/^[a-z]/, c => c.toUpperCase()).replace(/([a-z])([A-Z])/g, '$1 $2')
        .replace(/\b(Ai|Api|Usd|Kb|Dom)\b/g, word => word.toUpperCase()));
}

@customElement('seogeoaudit-settings')
export default class SettingsElement extends UmbLitElement {
    private health?: { status: string; checks: Record<string, string | number> };
    private healthRequest?: AbortController;
    private healthError = '';

    private async diagnostics() {
        this.healthRequest?.abort();
        const { signal } = this.healthRequest = new AbortController();
        this.health = undefined;
        this.healthError = '';
        this.requestUpdate();
        try {
            const api = new AuditApi(async () => (await this.getContext(UMB_AUTH_CONTEXT))?.getLatestToken() ?? '');
            const report = await api.request<SettingsElement['health']>('/health', signal);
            if (!signal.aborted) this.health = report;
        } catch (e) {
            if (!signal.aborted) this.healthError = (e as Error).message;
        } finally { this.requestUpdate(); }
    }

    private options?: Settings;
    private request?: AbortController;
    private dirty = false;
    private busy = false;
    private errors: string[] = [];
    private saved = false;
    private aliases?: { choices?: Record<string, Record<string,string[]>>; types: Record<string,string[]>; mappings: Record<string,Record<string,Record<string,string[] | null>>> };
    private type = '';
    private language = '*';
    private aliasStatus = '';
    private readonly fieldUrl = '/umbraco/management/api/v1/seogeoaudit/settings/fields';
    private readonly fieldNames = ['title', 'description', 'alt', 'links', 'headings', 'text', 'author', 'publishedDate', 'updatedDate', 'openGraph', 'contacts', 'schema'];

    private async saveAliases(event: SubmitEvent) {
        event.preventDefault();
        const data = new FormData(event.currentTarget as HTMLFormElement);
        const mapping = Object.fromEntries(this.fieldNames.map(name => {
            const value = String(data.get(name));
            return [name, value === '-' ? [] : value ? [value] : null];
        }));
        const { signal } = this.request = new AbortController();
        this.busy = true;
        this.requestUpdate();
        try {
            const token = await (await this.getContext(UMB_AUTH_CONTEXT))?.getLatestToken();
            const query = new URLSearchParams({ type: this.type, culture: this.language });
            const response = await fetch(this.fieldUrl + '?' + query, {
                method: 'PUT', signal, body: JSON.stringify(mapping),
                headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json' }
            });
            if (signal.aborted) return;
            if (!response.ok) throw new Error('Field update failed · HTTP ' + response.status);
            (this.aliases!.mappings[this.type] ??= {})[this.language] = mapping;
            this.aliasStatus = t('Fields saved');
        } catch (e) {
            if (!signal.aborted) this.aliasStatus = (e as Error).message;
        } finally {
            if (!signal.aborted) { this.busy = false; this.requestUpdate(); }
        }
    }

    private fieldForm() {
        if (!this.aliases) return nothing;
        const fields = this.aliases.types[this.type] || [];
        const values = this.aliases.mappings[this.type]?.[this.language];
        return html`<form @submit=${this.saveAliases}><fieldset ?disabled=${this.busy}>
            <legend>${t('SEO field mappings')}</legend>
            <label>${t('Document type')}<select @change=${(e: Event) => {
                this.type = (e.target as HTMLSelectElement).value; this.aliasStatus = ''; this.requestUpdate();
            }}>${Object.keys(this.aliases.types).map(t => html`<option>${t}</option>`)}</select></label>
            <label>${t('Language (* for all)')}<input required maxlength="20" .value=${this.language}
                @input=${(e: Event) => { this.language = (e.target as HTMLInputElement).value; this.aliasStatus = ''; this.requestUpdate(); }}></label>
            <p>${t('Map only fields that directly control the rendered output. These bindings never modify content.')}</p>
            ${fields.length ? html`${this.fieldNames.map(name => {
                const value = values?.[name];
                return html`<label>${label(name)}<select name=${name}>
                    <option value="" .selected=${value == null}>${t('Default')}</option>
                    <option value="-" .selected=${value?.length === 0}>${t('Disabled')}</option>
                    ${(this.aliases?.choices?.[this.type]?.[name] ?? fields).map(f => html`<option .selected=${value?.[0] === f}>${f}</option>`)}
                </select></label>`;
            })}<button>${t('Save fields')}</button>` : html`<p>${t('No compatible fields on this type.')}</p>`}
            <output aria-live="polite">${this.aliasStatus}</output>
        </fieldset></form>`;
    }

    private profiles?: { types: string[]; rules: { id: string; severity: string }[]; limits: Record<string,string>;
        profiles: { name: string; exclude: string[]; thresholds: Record<string,number>; severities: Record<string,string>; revision?: string }[]; file: Record<string,string>; saved: Record<string,string> };
    private profileType = '';
    private profileStatus = '';
    private readonly profileUrl = '/umbraco/management/api/v1/seogeoaudit/settings/profiles';

    private async saveProfile(event: SubmitEvent) {
        event.preventDefault();
        const type = this.profileType;
        const profile = String(new FormData(event.currentTarget as HTMLFormElement).get('profile'));
        const { signal } = this.request = new AbortController();
        this.busy = true;
        this.requestUpdate();
        try {
            const token = await (await this.getContext(UMB_AUTH_CONTEXT))?.getLatestToken();
            const response = await fetch(this.profileUrl + '?' + new URLSearchParams({ type, profile }), {
                method: 'PUT', signal, headers: { Authorization: 'Bearer ' + token }
            });
            if (signal.aborted) return;
            if (!response.ok) throw new Error(t('Profile update failed (HTTP {0}).', response.status));
            if (profile) this.profiles!.saved[type] = profile;
            else delete this.profiles!.saved[type];
            this.profileStatus = t('Profile saved. It applies to the next audit.');
        } catch (e) {
            if (!signal.aborted) this.profileStatus = (e as Error).message;
        } finally {
            if (!signal.aborted) { this.busy = false; this.requestUpdate(); }
        }
    }

    private reset = 0;
    private editing = 'default';
    private definitionStatus = '';

    private async writeDefinition(event: SubmitEvent) {
        event.preventDefault();
        const form = event.currentTarget as HTMLFormElement;
        const data = new FormData(form);
        const source = this.profiles!.profiles.find(p => p.name === this.editing)!;
        const remove = (event.submitter as HTMLButtonElement)?.value === 'delete';
        const name = remove ? source.name : String(data.get('name')).trim().toLowerCase();
        if (remove && !confirm(t('Delete this profile?'))) return;
        const revision = name === source.name ? source.revision : null;
        const exclude: string[] = [];
        const severities: Record<string,string> = {};
        const thresholds: Record<string,number> = {};
        data.forEach((value, key) => {
            if (key.startsWith('limit:') && value !== '') thresholds[key.slice(6)] = Number(value);
            if (!key.startsWith('rule:') || !value) return;
            if (value === 'Disabled') exclude.push(key.slice(5));
            else severities[key.slice(5)] = String(value);
        });
        const { signal } = this.request = new AbortController();
        this.busy = true;
        this.definitionStatus = '';
        this.requestUpdate();
        try {
            const token = await (await this.getContext(UMB_AUTH_CONTEXT))?.getLatestToken();
            const url = this.profileUrl + '/definitions/' + encodeURIComponent(name) + (revision ? '?revision=' + revision : '');
            const response = await fetch(url, {
                method: remove ? 'DELETE' : 'PUT', signal,
                headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json' },
                body: remove ? undefined : JSON.stringify({ thresholds, exclude, severities })
            });
            if (!response.ok) throw new Error(response.status === 409
                ? t('Profile conflict. Check the name and assignments or reload Settings.')
                : t('Profile update failed (HTTP {0}).', response.status));
            const refreshed = await response.json();
            if (signal.aborted) return;
            this.profiles = refreshed;
            this.editing = remove ? 'default' : name;
            this.definitionStatus = remove ? t('Profile deleted.') : t('Profile saved. It applies to the next audit.');
        } catch (error) {
            if (!signal.aborted) this.definitionStatus = (error as Error).message;
        } finally {
            if (!signal.aborted) { this.busy = false; this.requestUpdate(); }
        }
    }

    private profileEditor() {
        const data = this.profiles;
        if (!data?.rules) return nothing;
        const source = data.profiles.find(p => p.name === this.editing) ?? data.profiles[0];
        if (!source) return nothing;
        const get = <T,>(values: Record<string,T> | undefined, key: string) =>
            Object.entries(values ?? {}).find(([k]) => k.toLowerCase() === key.toLowerCase())?.[1];
        return html`<details><summary>${t('Edit page rules')}</summary>
            ${keyed(source.name + source.revision + this.reset, html`<form @submit=${this.writeDefinition}><fieldset ?disabled=${this.busy}>
                <label>${t('Source profile')}<select @change=${(e: Event) => {
                    this.editing = (e.target as HTMLSelectElement).value;
                    this.definitionStatus = '';
                    this.requestUpdate();
                }}>${data.profiles.map(p => html`<option .selected=${p === source}>${p.name}</option>`)}</select></label>
                <p>${t('Enter a new name to copy. Leave thresholds blank to inherit site settings. Recommendation has zero weight.')}</p>
                <label>${t('Custom profile name')}<input name="name" required pattern="[A-Za-z0-9_\\-]{1,50}"
                    .value=${source.revision ? source.name : ''}></label>
                <h4>${t('Thresholds')}</h4>
                ${Object.entries(data.limits).map(([key, value]) => html`<label>${label(key)}
                    <input type="number" min="0" step="1" name=${'limit:' + key} placeholder=${value}
                        .value=${String(get(source.thresholds, key) ?? '')}></label>`)}
                <h4>${t('Page checks')}</h4>
                ${data.rules.map(rule => {
                    const value = source.exclude.some(id => id.toLowerCase() === rule.id.toLowerCase())
                        ? 'Disabled' : get(source.severities, rule.id) ?? '';
                    return html`<label>${checkTitle(rule.id)} <code>${rule.id}</code>
                        <select name=${'rule:' + rule.id}>
                            <option value="" .selected=${!value}>${t('Default')} · ${t(rule.severity)}</option>
                            ${['Critical', 'Warning', 'Info', 'Recommendation', 'Disabled'].map(level =>
                                html`<option value=${level} .selected=${level === value}>${t(level)}</option>`)}
                        </select></label>`;
                })}
                <button type="submit">${t('Save page rules')}</button>
                <button type="button" @click=${() => { this.reset++; this.editing = 'default'; this.definitionStatus = ''; this.requestUpdate(); }}>${t('Reset to default')}</button>
                ${source.revision ? html`<button type="submit" value="delete" formnovalidate>${t('Delete profile')}</button>` : nothing}
                <output aria-live="polite">${this.definitionStatus}</output>
            </fieldset></form>`)}
        </details>`;
    }

    private profileForm() {
        if (!this.profiles?.types.length) return nothing;
        const { types, profiles, file, saved } = this.profiles;
        // Aliases are matched without regard to case on the server.
        const find = (values: Record<string,string>) =>
            Object.entries(values).find(([type]) => type.toLowerCase() === this.profileType.toLowerCase())?.[1];
        const current = find(saved), base = find(file) ?? 'default';
        const exclude = profiles.find(p => p.name.toLowerCase() === (current ?? base).toLowerCase())?.exclude ?? [];
        return html`<form @submit=${this.saveProfile}><fieldset ?disabled=${this.busy}>
            <legend>${t('Audit profiles')}</legend>
            <label>${t('Document type')}<select @change=${(e: Event) => {
                this.profileType = (e.target as HTMLSelectElement).value; this.profileStatus = ''; this.requestUpdate();
            }}>${types.map(type => html`<option .selected=${type === this.profileType}>${type}</option>`)}</select></label>
            <label>${t('Profile')}<select name="profile">
                <option value="" .selected=${!current}>${t('From configuration · {0}', base)}</option>
                ${profiles.map(p => html`<option value=${p.name} .selected=${p.name === current}>${p.name}</option>`)}
            </select></label>
            <button>${t('Save profile')}</button>
            <output aria-live="polite">${this.profileStatus}</output>
            ${exclude.length ? html`<details><summary>${t('Checks that do not apply')} · ${exclude.length}</summary>
                <ul>${exclude.map(id => html`<li>${checkTitle(id)} <code>${id}</code></li>`)}</ul></details>`
                : html`<p>${t('Every check applies to this type.')}</p>`}
        </fieldset></form>`;
    }

    private sites?: { siteId: number; domain: string }[];
    private connection = '';
    private readonly integrationsUrl = '/umbraco/management/api/v1/seogeoaudit/integrations';

    private async testConnection(event: SubmitEvent) {
        event.preventDefault();
        const fields = new FormData(event.currentTarget as HTMLFormElement);
        const site = fields.get('site');
        const provider = String(fields.get('provider'));
        const { signal } = this.request = new AbortController();
        this.connection = '';
        this.busy = true;
        this.requestUpdate();
        try {
            const token = await (await this.getContext(UMB_AUTH_CONTEXT))?.getLatestToken();
            if (!token) throw new Error();
            const response = await fetch(this.integrationsUrl + '/' + site + '/test/' + provider, {
                method: 'POST', signal, headers: { Authorization: 'Bearer ' + token }
            });
            if (!signal.aborted) this.connection = response.ok
                ? label(provider) + ' · ' + label((await response.json()).status.replaceAll('_', ' '))
                : 'Connection test failed (HTTP ' + response.status + ').';
        } catch {
            if (!signal.aborted) this.connection = t('Connection test unavailable.');
        } finally {
            if (!signal.aborted) { this.busy = false; this.requestUpdate(); }
        }
    }

    private readonly beforeUnload = (event: BeforeUnloadEvent) => {
        if (!this.dirty) return;
        event.preventDefault();
        event.returnValue = true;
    };

    private readonly guard = (event: Event) => {
        if (!this.dirty || !event.cancelable || event.defaultPrevented) return;
        if (event instanceof MouseEvent) {
            const link = event.composedPath().find(node => node instanceof HTMLAnchorElement);
            if (!link || link.target === '_blank' || event.ctrlKey || event.metaKey || event.shiftKey) return;
        }
        if (!window.confirm(t('Discard unsaved audit settings?'))) {
            event.preventDefault();
            event.stopImmediatePropagation();
        }
    };

    private readonly navigation = (window as Window & { navigation?: EventTarget }).navigation;

    override connectedCallback() {
        super.connectedCallback();
        window.addEventListener('beforeunload', this.beforeUnload);
        if (this.navigation) this.navigation.addEventListener('navigate', this.guard);
        else window.addEventListener('click', this.guard, true);
        void this.diagnostics();
        if (!this.options) void this.sync();
    }

    override disconnectedCallback() {
        this.request?.abort();
        this.busy = false;
        window.removeEventListener('beforeunload', this.beforeUnload);
        this.navigation?.removeEventListener('navigate', this.guard);
        window.removeEventListener('click', this.guard, true);
        this.healthRequest?.abort();
        super.disconnectedCallback();
    }

    private async sync(input?: Settings) {
        const { signal } = this.request = new AbortController();
        this.busy = true;
        this.errors = [];
        this.requestUpdate();
        try {
            const token = await (await this.getContext(UMB_AUTH_CONTEXT))?.getLatestToken();
            if (!token) throw new Error(t('Sign in to the backoffice to continue.'));
            const response = await fetch('/umbraco/management/api/v1/seogeoaudit/settings', {
                method: input ? 'PUT' : 'GET', signal, cache: 'no-store',
                headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json' },
                body: input ? JSON.stringify(input) : undefined,
            });
            if (response.status === 401) throw new Error(t('Session expired. Sign in again.'));
            if (response.status === 403) throw new Error(t('Settings permission required.'));
            if (!response.ok) {
                const details = await response.json().catch(() => null);
                throw new Error(Array.isArray(details) ? details.join(' ') : t('Settings request failed (HTTP {0}).', response.status));
            }
            const next: Settings = input ?? await response.json();
            if (!input) {
                const sites = await fetch(this.integrationsUrl + '/sites', {
                    headers: { Authorization: 'Bearer ' + token }, signal, cache: 'no-store'
                });
                const list = sites.ok ? await sites.json() : undefined;
                const fields = await fetch(this.fieldUrl, { headers: { Authorization: 'Bearer ' + token }, signal });
                const aliases = fields.ok ? await fields.json() : undefined;
                const profiles = await fetch(this.profileUrl, { headers: { Authorization: 'Bearer ' + token }, signal, cache: 'no-store' });
                const assigned = profiles.ok ? await profiles.json() : undefined;
                if (signal.aborted) return;
                this.sites = list;
                this.aliases = aliases;
                this.profiles = assigned;
                this.profileType = assigned?.types[0] ?? '';
                this.type = Object.keys(aliases?.types ?? {})[0] || '';
            }
            this.connection = '';
            if (signal.aborted) return;
            for (const group of Object.values(next.integrations))
                for (const key of Object.keys(group))
                    if (/secret|apiKey/i.test(key)) group[key] = '';
            this.options = next;
            this.dirty = false;
            this.saved = !!input;
            if (input) this.shadowRoot?.querySelectorAll<HTMLInputElement>('input[type=password]').forEach(el => el.value = '');
        } catch (error) {
            if (!signal.aborted) this.errors = [(error as Error).message];
        } finally {
            if (!signal.aborted) {
                this.busy = false;
                this.requestUpdate();
            }
        }
    }

    private read(form: HTMLFormElement) {
        const draft = structuredClone(this.options!);
        for (const control of form.querySelectorAll<HTMLInputElement | HTMLTextAreaElement>('input,textarea')) {
            const path = control.name.split('.');
            const key = path.pop()!;
            let group: Record<string, unknown> = draft as unknown as Record<string, unknown>;
            for (const part of path) group = group[part] as Record<string, unknown>;
            if (control instanceof HTMLTextAreaElement)
                group[key] = control.value.split(/\r?\n/).map(line => line.trim()).filter(Boolean);
            else if (control.type === 'checkbox') group[key] = control.checked;
            else if (control.type === 'number') group[key] = control.valueAsNumber;
            else group[key] = control.value;
        }
        return draft;
    }

    private changed(event: Event) {
        const draft = this.read(event.currentTarget as HTMLFormElement);
        this.dirty = JSON.stringify(draft) !== JSON.stringify(this.options);
        this.saved = false;
        this.errors = validate(draft);
        this.requestUpdate();
    }

    private save(event: SubmitEvent) {
        event.preventDefault();
        if (this.busy || !this.dirty) return;
        const draft = this.read(event.currentTarget as HTMLFormElement);
        this.errors = validate(draft);
        if (!this.errors.length) void this.sync(draft);
        else this.requestUpdate();
    }

    private fields(prefix: string, group: Group) {
        return Object.entries(group).map(([key, value]) => {
            const name = prefix ? prefix + '.' + key : key;
            const secret = /secret|apiKey/i.test(key);
            if (typeof value === 'boolean')
                return html`<label><input type="checkbox" name=${name} .checked=${value}> ${label(key)}</label>`;
            if (Array.isArray(value))
                return html`<label>${label(key)} ${t('(one per line)')}<textarea name=${name} .value=${value.join('\n')}></textarea></label>`;
            return html`<label>${label(key)}
                <input name=${name} type=${typeof value === 'number' ? 'number' : secret ? 'password' : 'text'}
                    step="1" .value=${String(value)}
                    ?required=${typeof value === 'number' || key === 'cron'}
                    autocomplete=${secret ? 'new-password' : 'off'}
                    placeholder=${secret ? t('Leave blank to keep current value') : ''}>
            </label>`;
        });
    }

    override render() {
        const o = this.options;
        return html`
            <form @submit=${this.save} @input=${this.changed}>
                <header>
                    <h2>${t('Audit settings')}</h2>
                    <span role="status">${this.busy ? t('Working…') : this.dirty ? t('Unsaved changes') : this.saved ? t('Saved') : ''}</span>
                    ${o ? html`<button ?disabled=${!this.dirty || this.busy}>${t('Save')}</button>` :
                        !this.busy ? html`<button type="button" @click=${() => this.sync()}>${t('Retry')}</button>` : nothing}
                </header>
                <details>
                    <summary>${t('Plugin health')} · ${(this.health && t(this.health.status)) ?? (this.healthError ? t('Unavailable') : t('Checking…'))}</summary>
                    ${this.healthError || Object.entries(this.health?.checks ?? {}).map(([key,value]) =>
                        html`<p>${label(key)} · ${key === 'lastSuccessUtc' && value !== t('Never') ? localDate(String(value)) : t(String(value))}</p>`)}
                    <button type="button" @click=${this.diagnostics}>${t('Refresh diagnostics')}</button>
                </details>
                ${this.errors.length ? html`<ul role="alert">${this.errors.map(error => html`<li>${error}</li>`)}</ul>` : nothing}
                ${o ? html`
                    <fieldset ?disabled=${this.busy}><legend>${t('Thresholds')}</legend>${this.fields('thresholds', o.thresholds)}</fieldset>
                    <fieldset ?disabled=${this.busy}><legend>${t('Scope')}</legend>${this.fields('scope', o.scope)}</fieldset>
                    <fieldset ?disabled=${this.busy}><legend>${t('Schedule')}</legend>
                        <h3>${t('Plugin')}</h3>${this.fields('', { enabled: o.enabled })}
                        <h3>${t('Scheduled audits')}</h3>${this.fields('schedule', o.schedule)}
                        <h3>${t('Engine')}</h3>${this.fields('engine', o.engine)}
                        <h3>${t('Storage')}</h3>${this.fields('storage', o.storage)}
                    </fieldset>
                    <fieldset ?disabled=${this.busy || !this.sites}><legend>${t('Integrations')}</legend>
                        ${Object.entries(o.integrations).filter(([key]) => key !== 'googleSearchConsole' || o.canManageSearchConsole).map(([key, group]) => html`
                            <h3>${label(key)}</h3>${this.fields('integrations.' + key, group)}`)}
                    </fieldset>
                ` : nothing}
            </form>
            ${this.fieldForm()}
            ${this.profileForm()}
            ${this.profileEditor()}
            ${this.sites ? html`<form @submit=${this.testConnection}>
                <fieldset ?disabled=${this.busy || this.dirty}><legend>${t('Test connection')}</legend>
                ${this.sites.length ? html`
                    <label>${t('Site')}<select name="site">${this.sites.map(s => html`<option value=${s.siteId}>${s.domain}</option>`)}</select></label>
                    <label>${t('Provider')}<select name="provider">
                        <option value="googleSearchConsole">Google Search Console</option>
                        <option value="pageSpeedInsights">PageSpeed Insights</option>
                        <option value="googleBusinessProfile">Google Business Profile</option>
                    </select></label>
                    <button>${t('Test connection')}</button>
                    <output aria-live="polite">${this.connection}</output>`
                    : html`<p>${t('Add a site ID and domain in')} <code>ExternalServices.Sites</code> to enable connection tests.</p><button disabled>${t('Test connection')}</button>`}
                </fieldset>
            </form>` : nothing}`;
    }

    static override styles = css`
        :host{overflow-wrap:anywhere}button,select{max-width:100%;white-space:normal}header,footer{flex-wrap:wrap}
        :host{display:block;overflow:auto;height:100%;color:var(--uui-color-text,#202036)}
        form{max-width:980px;margin:auto;padding:0 20px 24px}
        header{position:sticky;top:0;display:flex;align-items:center;gap:16px;background:var(--uui-color-surface,white);padding:10px 16px}
        h2{margin-right:auto}h3{grid-column:1/-1;margin:8px 0 0}
        fieldset{min-width:0;background:var(--uui-color-surface,white);border:1px solid var(--uui-color-border,#ddd);
            border-radius:8px;margin:20px 0;padding:20px;display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,320px),1fr));gap:16px}
        legend{font-weight:bold;font-size:18px}label{align-self:center}
        input:not([type=checkbox]),textarea,select{box-sizing:border-box;display:block;margin-top:6px;width:100%;font:inherit;
            padding:8px;border:1px solid #93939e;border-radius:4px}textarea{min-height:84px;resize:vertical}
        button{background:var(--uui-color-interactive,#3544b1);color:white;border:0;border-radius:4px;padding:10px 20px;cursor:pointer}
        button:disabled{opacity:.55;cursor:default}[role=alert]{color:#b32632}
    `;
}
