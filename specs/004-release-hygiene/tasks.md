# Tasks: Гигиена кода, сборка и выпуск

Для изменений поведения тесты пишутся первыми и должны упасть. `src/...` — это `src/Meresoft.Umbraco.SeoGeoAudit`.

## Phase 1: Чистка (US5, основа для остального)

- [ ] T001 [US5] Удалить `IAutoFix`, `AutoFixResult`, `ApplyFixAsync`, `AutoFixable`, `AiVisibilityOptions`; тест: старые сохранённые настройки с удалёнными ключами читаются
- [ ] T002 [US5] `src/.../Engine/RunState.cs` вместо полей `AuditDbContext`; зависимости `AuditRunner` и `SeoGeoAuditService` через конструктор
- [ ] T003 [US5] Убрать ветки для тестов: `EmptyProvider`, `RequestServices == null`, `IsRelational()` (`ILeaseStore`), необязательные сервисы движка

## Phase 2: US3 и US4 — доступ и границы

- [ ] T004 [US4] Тесты границ, путей исключения, длины токена, `no-store` у всех контроллеров, приведения старых настроек
- [ ] T005 [US3] Тест: Search Console доступен только администратору
- [ ] T006 [US4] Таблица границ в `src/.../Configuration/SeoGeoAuditOptionsValidator.cs`, схема, документация, `settings.element.ts`
- [ ] T007 [US3] [US4] `src/.../Backoffice/Controllers/AuditControllerBase.cs`, роль в `GscOAuthController`, лимит токена

## Phase 3: US1 — база и пакет

- [ ] T008 [US1] Тесты: неподдерживаемая база — 503 с причиной, `/health` — `Unsupported`, фоновые задачи молчат; строка подключения читается заново
- [ ] T009 [US1] `src/.../Data/AuditDatabase.cs`, композер, миграции, планировщик, обслуживание, диагностика, сообщения клиента
- [ ] T010 [US1] Метаданные и инструкция пакета, проверка состава файла

## Phase 4: US2 — автоматическая проверка

- [ ] T011 [US2] Все проекты в `.slnx`, `Directory.Build.props`, lock-файлы, `global.json`, `.nvmrc`; уязвимость в `tools/GenerateChecksDoc`
- [ ] T012 [US2] `.github/workflows/ci.yml`, `.github/dependabot.yml`

## Phase 5: Проверка

- [ ] T013 Документация и CHANGELOG
- [ ] T014 Сборка без предупреждений, Unit, Integration на SQL Server, E2E, каталог проверок
- [ ] T015 Чистый сайт на SQL Server и на SQLite из собранного пакета
