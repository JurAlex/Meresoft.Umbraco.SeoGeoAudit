# Tasks: Оценка v3 и профили документов

Для каждой истории тесты пишутся первыми и должны упасть. `[P]` — можно параллельно.

## Phase 1: Основа

- [x] T001 Добавить `Recommendation`, `NotApplicable`, `CheckResult.NotApplicable` в `src/.../Abstractions/`
- [x] T002 Тесты расчёта v3 в `tests/Unit/AuditScoringTests.cs`: вес 0, `NotApplicable` вне покрытия, версия, потолок, старая тема GEO
- [x] T003 Реализовать v3 в `src/.../Engine/AuditScoring.cs` и числе проверок

## Phase 2: US1 — одна причина, одно замечание (P1)

- [x] T004 [P] [US1] Тесты зависимых проверок, директив и robots в `tests/Unit/ScoringV3ChecksTests.cs`
- [x] T005 [US1] Зависимые проверки H1/title/description → `NotApplicable`
- [x] T006 [US1] Общий разбор директив robots; переписать `MetaRobotsFollowCheck`
- [x] T007 [US1] Вывести `tech.robots.ai-crawlers`, сохранить чтение старых строк
- [x] T008 [US1] `schema.organization` и `schema.website` → Root с реальным адресом страницы

## Phase 3: US2 — оценка (P1)

- [x] T009 [US2] Девять рекомендаций и диагностика медиафайлов
- [x] T010 [P] [US2] Тесты блокирующих причин в `tests/Unit/SiteBlockersTests.cs`
- [x] T011 [US2] `Engine/SiteBlockers.cs`, наблюдение в `PageContentCache`, применение в `AuditRunner`
- [x] T012 [US2] Потолок в панели и снимках; счётчики рекомендаций и фильтр в API
- [x] T013 [US2] Экспорт CSV, JSON, Markdown

## Phase 4: US3 — профили (P2)

- [x] T014 [P] [US3] Тесты разрешения и проверки профилей в `tests/Unit/DocumentProfilesTests.cs`
- [x] T015 [US3] `ProfileOptions`, проверка, `DocumentProfiles`, регистрация
- [x] T016 [US3] Миграция `ResultProfiles`, `ResultScope.Profile`
- [x] T017 [US3] Применение в `AuditRunner` и `AuditPageAsync`
- [x] T018 [US3] `ProfilesController` и его тесты (права, 400, действие без перезапуска)

## Phase 5: US4 — версии (P2)

- [x] T019 [US4] Тест чтения прогона v2 и сравнения v2/v3 в `tests/Integration`
- [x] T020 [US4] Версия из прогона в панели, странице результата и виджете

## Phase 6: Клиент и документация

- [x] T021 Клиент: рекомендации, диагностика, причины, профиль, форма Settings, тренд v3
- [x] T022 [P] `appsettings.schema.json`, `docs/`, `README.md`, `CHANGELOG.md`, генератор и `docs/checks.md`
- [x] T023 Сборка без предупреждений, Unit, Integration, проверка типов клиента, E2E насколько доступно

Порядок: Phase 1 → 2 → 3 → 4 → 5 → 6. Минимальный полезный объём: Phase 1–3.
