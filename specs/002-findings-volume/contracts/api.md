# API

База: `/umbraco/management/api/v1/seogeoaudit`.

- `GET /runs/{id}/problems?siteId=&categories=&url=&severity=` (право Read) →
  `{ items: [{ checkId, category, severity, status, priority, diagnostic, scope, count, cause, placeCount, places: [{ documentType, templateId, template, affected, checked }] }] }`.
  `cause`: `Layout`, `Template`, `Pages` или `null`. Порядок: важность, затем число мест. Нет доступа к прогону → 404, к сайту → 403.
- `GET /runs/{id}/results`: новые фильтры `documentType`, `templateId`.
- `GET /runs/{id}/diff/{from}?page=1&pageSize=200`: `entries` — страница изменений, `totalEntries` — их число. `pageSize` от 1 до 200.
- `GET /runs/{id}/export`: ответ передаётся по частям, без `Content-Length`.
  - CSV: в конец добавлены `ViolationCount` и `Violations` (через ` | `).
  - JSON: нарушения в `DetailsJson`; в `contexts` добавлены `DocumentType`, `TemplateId`.
  - Markdown: в конец таблиц добавлен столбец `Violations`.
- C#: `ISeoGeoAuditService.ExportAsync` и `IReportingService.ExportAsync` пишут в переданный `Stream`; `DiffAsync` принимает `skip` и `take`; `ICheckResultRepository.StreamByRunAsync` возвращает `IAsyncEnumerable`.
