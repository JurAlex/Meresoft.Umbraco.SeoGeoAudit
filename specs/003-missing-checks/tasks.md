# Tasks: Недостающие проверки ссылок, статусов и canonical

**Input**: `specs/003-missing-checks/` (plan, spec, research, data-model)

Тест пишется первым и падает по ожидаемой причине.

## Phase 1: Основа

- [x] T001 `RunScope` (выбранные проверки, профили, адреса страниц) в `src/.../Engine/RunScope.cs`, подключение в `AuditRunCache.cs`, `AuditRunner.cs`, `SeoGeoAuditService.cs`; тесты в `tests/Unit/RunScopeTests.cs`

## Phase 2: US1 — статус страницы (P1)

Независимая проверка: страница с 404 вне sitemap даёт одно замечание.

- [x] T002 [P] [US1] Три сценария, цикл, переход на HTTP, 429 в `tests/Unit/Checks/Technical/HttpPageStatusCheckTests.cs`
- [x] T003 [US1] `src/.../Checks/Technical/HttpPageStatusCheck.cs` и регистрация (`TechnicalChecksRegistration.cs`, `CheckScopes.cs`, `FindingClassification.cs`, `en-US.ts`)
- [x] T004 [US1] Одно замечание с `HttpStatus4xxCheck.cs`, `HttpStatus5xxCheck.cs`, `HttpRedirectChainCheck.cs`; тест прогона в `tests/Integration/MissingChecksTests.cs`

## Phase 3: US2 — битые ссылки (P1)

Независимая проверка: ссылка с 404 на трёх страницах запрошена один раз и дала три замечания.

- [x] T005 [P] [US2] Три сценария, `GET` после `HEAD`, 401/403, 429, другой хост, `<base>`, исключённые пути в `tests/Unit/Checks/OnPage/LinksBrokenInternalCheckTests.cs`
- [x] T006 [US2] `src/.../Engine/LinkProbes.cs` и запрос без кеша в `PageContentCache.cs`; защита времени
- [x] T007 [US2] `src/.../Checks/OnPage/LinksBrokenInternalCheck.cs`, регистрация, тест прогона

## Phase 4: US3 — цель canonical (P2)

Независимая проверка: canonical на ошибку, перенаправление и `noindex` дают по одному замечанию.

- [x] T008 [P] [US3] Сценарии в `tests/Unit/Checks/Technical/CanonicalTargetCheckTests.cs`
- [x] T009 [US3] `CanonicalTarget.cs`, `CanonicalTargetCheck.cs`, согласование `CanonicalSelfCheck.cs`, регистрация, тест прогона

## Phase 5: Завершение

- [x] T010 [P] 99 проверок: `tools/GenerateChecksDoc/Program.cs`, `docs/checks.md`, `tests/UmbracoHost/Program.cs`, `tests/Integration`, `tests/E2E/english.spec.ts`, `README.md`, `docs/`, `CHANGELOG.md`
- [x] T011 Сборка без предупреждений, Unit, Integration, SQL Server, типы клиента, E2E, сверка каталога, одноразовый Umbraco

Порядок: Phase 1 → 5. US3 не зависит от US2. Минимальный полезный объём: Phase 1–2.
