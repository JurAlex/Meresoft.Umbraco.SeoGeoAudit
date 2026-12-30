import { locale, t } from './localization.js';
export type RunStatus = 'Running' | 'Completed' | 'Failed' | 'Cancelled';
export type ResultStatus = 'Passed' | 'Failed' | 'Skipped' | 'Error' | 'NotApplicable' | 'Ignored';

export interface ScoreDto {
    healthScore: number;
    hasScore: boolean;
    coverage: number;
}

export interface Blocker { possible?: boolean; evidenceGap?: string; siteId: number; reason: 'Unavailable' | 'RobotsDisallowAll' | 'NoindexEverywhere'; cap: number }

export interface RunDto extends ScoreDto {
    id: string;
    siteId: number | null;
    culture: string | null;
    startedAtUtc: string;
    finishedAtUtc: string | null;
    status: RunStatus;
    trigger: string;
    comparableRunId?: string;
    truncated?: boolean;
    priorityCounts?: number[];
    totalChecks: number;
    passedChecks: number;
    failedChecks: number;
    scoreVersion: number;
    skippedChecks: number | null;
    errorChecks: number | null;
    metrics: { geoRecommendations?: number; pageMode?: 'Quick' | 'Complete'; criticalCount: number; warningCount: number; infoCount: number; blockers?: Blocker[]; capped?: boolean; seo: ScoreDto; geo: ScoreDto; categories: Record<string, ScoreDto> } | null;
    errorMessage: string | null;
}

export interface ResultDto {
    documentType?: string;
    id: string;
    auditRunId: string;
    checkId: string;
    category: string;
    severity: string;
    status: ResultStatus;
    message: string | null;
    pageUrl: string | null;
    culture?: string | null;
    documentId: number | null;
    documentKey?: string;
    siteId?: number;
    priority?: string;
    editorVariant?: string;
    editorField?: string;
    resolutionTarget?: string;
    profile?: string | null;
    diagnostic?: boolean;
    scope?: string;
    detailsJson: string | null;
    durationMs: number;
    ignoreScopes?: IgnoreScope[];
}

export type IgnoreScope = 'Page' | 'DocumentType' | 'Site';
export interface IgnoredDto {
    id: string; siteId: number; checkId: string; documentType: string | null; documentId: number | null; documentKey?: string | null;
    documentName?: string | null; reason: string; expiresAtUtc: string | null; createdAtUtc: string; createdBy: string; expired: boolean; canRemove: boolean; restoredAtUtc?: string | null; restoredByUserId?: number | null;
}

/** Pages of one document type and template. Template ID 0 means no template. */
export type GroupBy = 'page' | 'documentType' | 'template';
export interface FindingGroup {
    url?: string; documentType?: string; templateId?: number; template?: string; pages: number; occurrences: number;
}

export interface ProblemPlace { documentType: string; templateId: number; template: string | null; affected: number; checked: number }

export interface ProblemDto {
    checkId: string;
    category: string;
    severity: string;
    status: ResultStatus;
    priority?: string | null;
    diagnostic: boolean;
    scope: string | null;
    count: number;
    cause: 'Layout' | 'Template' | 'Pages' | null;
    placeCount: number;
    places: ProblemPlace[];
}

export interface PageResponse<T> {
    priorityCounts?: number[];
    items: T[];
    total: number;
    page: number;
    pageSize: number;
}

export interface RunAuditRequest {
    siteId?: number;
    culture?: string;
    full?: boolean;
    includePerformance?: boolean;
    includeGeo?: boolean;
    onlyChecks?: string[];
}

interface Pagination { page?: number; pageSize?: number }
export interface ResultsFilter extends Pagination {
    priority?: string; category?: string; severity?: string; status?: ResultStatus;
    siteId?: number; categories?: string[]; checkId?: string; url?: string; exactUrl?: boolean;
    sort?: string; descending?: boolean;
    missingGroup?: GroupBy; target?: string; issues?: boolean; documentType?: string; templateId?: number;
}
export interface RunsFilter extends Pagination { siteAuditsOnly?: boolean; siteId?: number; status?: RunStatus; from?: string; to?: string }

const root = '/umbraco/management/api/v1/seogeoaudit';

function query(filter: RunsFilter | ResultsFilter): string {
    const params = new URLSearchParams();
    for (const [key, value] of Object.entries(filter)) {
        if (Array.isArray(value)) { for (const item of value) params.append(key, item); continue; }
        if (value !== undefined && value !== '') params.set(key, String(value));
    }
    return params.size ? '?' + params : '';
}

// SQL datetime2 values may arrive without a timezone suffix.
export function localDate(utc: string): string {
    return new Date(/(Z|[+-]\d\d:\d\d)$/i.test(utc) ? utc : utc + 'Z').toLocaleString(locale);
}

// The server explains why the whole plugin is off, for example on an unsupported database.
export async function unavailable(response: Response): Promise<string | undefined> {
    return response.status === 503 ? (await response.json().catch(() => undefined))?.detail : undefined;
}

export class AuditApi {
    constructor(private readonly token: () => Promise<string>) {}

    async request<T>(path: string, signal?: AbortSignal, body?: object, method = body ? 'POST' : 'GET'): Promise<T> {
        const token = await this.token();
        if (!token) throw new Error(t('Sign in to the backoffice to continue.'));
        const headers = new Headers({ Authorization: 'Bearer ' + token, Accept: 'application/json' });
        if (body) headers.set('Content-Type', 'application/json');
        const response = await fetch(root + path, {
            method, headers, signal, cache: 'no-store',
            body: body ? JSON.stringify(body) : undefined,
        });
        if (!response.ok) {
            if (response.status === 401) throw new Error(t('Session expired. Sign in again.'));
            if (response.status === 403) throw new Error(t('You do not have permission for this action.'));
            if (response.status === 400 || response.status === 409) {
                // The reason arrives as plain text or as a JSON string, depending on the formatters of the site.
                const text = await response.text();
                let reason: unknown = text;
                try { reason = JSON.parse(text); } catch { /* plain text */ }
                if (typeof reason === 'string' && reason) throw new Error(reason);
            }
            throw new Error(await unavailable(response) ?? t('Audit request failed (HTTP {0}).', response.status));
        }
        return response.status === 204 ? undefined as T : response.json();
    }

    runs(filter: RunsFilter = {}, signal?: AbortSignal) {
        return this.request<PageResponse<RunDto>>('/runs' + query(filter), signal);
    }

    run(id: string, signal?: AbortSignal) {
        return this.request<RunDto>('/runs/' + encodeURIComponent(id), signal);
    }

    start(body: RunAuditRequest, signal?: AbortSignal) {
        return this.request<{ runId: string }>('/runs', signal, body);
    }

    results(id: string, filter: ResultsFilter = {}, signal?: AbortSignal) {
        return this.request<PageResponse<ResultDto>>('/runs/' + encodeURIComponent(id) + '/results' + query(filter), signal);
    }

    findingGroups(id: string, filter: ResultsFilter & { by: GroupBy }, signal?: AbortSignal) {
        return this.request<PageResponse<FindingGroup>>('/runs/' + encodeURIComponent(id) + '/problems/groups' + query(filter), signal);
    }

    problems(id: string, filter: Pick<ResultsFilter, 'siteId' | 'categories' | 'url'>, signal?: AbortSignal) {
        return this.request<{ items: ProblemDto[] }>('/runs/' + encodeURIComponent(id) + '/problems' + query(filter), signal);
    }

    async download(id: string, format: string, signal: AbortSignal) {
        const response = await fetch(root + '/runs/' + id + '/export?format=' + format, {
            signal, headers: { Authorization: 'Bearer ' + await this.token() }
        });
        if (!response.ok) throw new Error(response.status === 403 ? t('Export permission required.') : 'Export failed · HTTP ' + response.status);
        const file = await response.blob();
        if (signal.aborted) return;
        const link = document.createElement('a');
        link.href = URL.createObjectURL(file);
        link.download = 'audit-' + id + '.' + format;
        link.click();
        setTimeout(() => URL.revokeObjectURL(link.href), 1000);
    }

    async failures(id: string, signal?: AbortSignal): Promise<ResultDto[]> {
        const rows: ResultDto[] = [];
        for (let page = 1; ; page++) {
            const data = await this.results(id, { page, pageSize: 200, status: 'Failed' }, signal);
            rows.push(...data.items);
            if (!data.items.length || rows.length >= data.total) return rows;
        }
    }
}
