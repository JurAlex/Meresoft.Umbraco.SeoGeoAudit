# Tasks: Полные замечания и большие отчёты

Для каждой истории тесты пишутся первыми и должны упасть. `[P]` — можно параллельно.
`src/...` — это `src/Meresoft.Umbraco.SeoGeoAudit`.

## Phase 1: Основа

- [x] T001 Тестовая база на настоящем SQL Server по `SEOGEO_SQLSERVER` и настоящим миграциям в `tests/Integration/SqlServerTests.cs`

## Phase 2: US3 — экспорт (P2, раньше US1: он снимает риск роста `DetailsJson`)

Независимая проверка: выгрузка совпадает с прежней по полям, запись идёт частями.

- [x] T002 [US3] Тесты: форма JSON, CSV и Markdown прежняя, запись частями, обрыв при сбое — `tests/Integration/ExportTests.cs` и SQL Server
- [x] T003 [US3] Чтение результатов вместе с областью одним запросом в `src/.../Reporting/ReportingService.cs`; интерфейс хранилища не расширяется
- [x] T004 [US3] Потоковая запись в `src/.../Reporting/ReportingService.cs`, `ExportController.cs`, `SeoGeoAuditService.cs`

## Phase 3: US1 — все нарушения (P1)

Независимая проверка: семь картинок без alt дают одно замечание с семью адресами.

- [ ] T005 [P] [US1] Тесты перечня, лимита 50, повторов, `target` до 500 знаков и сбоя после нарушения в `tests/Unit/ViolationsTests.cs`
- [ ] T006 [US1] `src/.../Engine/Violations.cs` и 14 проверок из research R3
- [ ] T007 [US1] Нарушения в CSV и Markdown (`src/.../Reporting/ReportingService.cs`) и в отчёте (`src/.../Backoffice/Client/latest-site-audit.ts`)

## Phase 4: US2 — группировка (P1)

Независимая проверка: проблема на всех страницах шаблона — одна строка с причиной `Template`.

- [ ] T008 [US2] Тесты группировки, причины, прав, старых строк в `tests/Integration/ProblemsTests.cs` и на SQL Server
- [ ] T009 [US2] `DocumentType nvarchar(255) NULL`, `TemplateId int NULL`: `src/.../Data/ResultScope.cs`, миграция `ResultTemplates.cs`, запись в `AuditRunner.cs` и `SeoGeoAuditService.cs`
- [ ] T010 [US2] `src/.../Engine/ProblemReport.cs`, `src/.../Backoffice/Controllers/ProblemsController.cs`, фильтры в `ResultsController.cs`
- [ ] T011 [US2] Вид по проблемам и переключатель в `src/.../Backoffice/Client/latest-site-audit.ts`; `tests/E2E/problems.spec.ts`

## Phase 5: US4 — сравнение (P2)

Независимая проверка: числа совпадают с прежним алгоритмом на случайных данных.

- [ ] T012 [US4] Тесты сравнения, страниц изменений и сверка с прежним алгоритмом в `tests/Integration/DiffTests.cs` и на SQL Server
- [ ] T013 [US4] `src/.../Data/RunComparison.cs`, `SeoGeoAuditService.DiffAsync`, `RunsController.Diff`

## Phase 6: US5 — измерения (P3)

- [ ] T014 [US5] Режим `--report-rows` в `tests/Load`
- [ ] T015 [US5] Прогон на 10 000 страниц и 1 млн строк, запись в `docs/performance.md`; решение об индексе

## Phase 7: Завершение

- [ ] T016 [P] `docs/`, `README.md`, `CHANGELOG.md`
- [ ] T017 Сборка без предупреждений, Unit, Integration, SQL Server, типы клиента, E2E

Порядок: Phase 1 → 7. Минимальный полезный объём: Phase 1–3. T005 не зависит от Phase 2.
