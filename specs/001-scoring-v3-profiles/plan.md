# Implementation Plan: Оценка v3 и профили документов

**Branch**: `001-scoring-v3-profiles` | **Date**: 2026-12-29 | **Spec**: [spec.md](spec.md)

## Summary

Убрать повторные и неверно названные замечания, ввести рекомендации без веса и потолок 30% для
закрытого от поиска сайта, добавить профили по типу документа. Всё выходит одной версией расчёта v3.
Правила хранятся в самих результатах (важность, статус `NotApplicable`), поэтому старые отчёты
читаются прежним кодом и не пересчитываются. Обоснования: [research.md](research.md).

## Technical Context

**Language/Version**: C# / .NET 10, TypeScript 5.9

**Primary Dependencies**: Umbraco 17, EF Core, AngleSharp, Lit; новых зависимостей нет

**Storage**: SQL Server; одна миграция: `SeoGeoAuditResultScopes.Profile nvarchar(50) NULL`

**Testing**: xUnit + NSubstitute (`tests/Unit`, `tests/Integration`), Playwright (`tests/E2E`)

**Target Platform**: сервер ASP.NET Core с Umbraco 17, backoffice в браузере

**Project Type**: пакет-плагин с серверной частью и клиентом backoffice

**Performance Goals**: не больше одного дополнительного обращения на домен сайта за прогон

**Constraints**: старые отчёты без изменений; без настройки профилей набор проверок страницы прежний

**Scale/Scope**: до 10 000 страниц за прогон, 96 проверок (было 97)

## Constitution Check

| Принцип | До проектирования | После |
|---|---|---|
| I. Надёжность прежде новинок | Да: сбой чтения robots.txt и повреждённая запись сопоставления не прерывают аудит | Да |
| II. Одно обоснованное замечание | Да: цель фичи | Да |
| III. Версия оценки | Да: v3, пересчёта нет | Да: версия берётся из прогона |
| IV. Тест до исправления | Да: порядок задан в tasks.md | Да |
| V. Только чтение, без утечек | Да: в причинах только вид и ID сайта | Да |

Отступлений нет.

## Project Structure

```text
specs/001-scoring-v3-profiles/
├── plan.md, research.md, data-model.md, quickstart.md, tasks.md
└── contracts/{api,configuration,export}.md

src/Meresoft.Umbraco.SeoGeoAudit/
├── Abstractions/      # AuditSeverity, AuditStatus, CheckResult
├── Checks/            # H1/title/description, robots, рекомендации
├── Configuration/     # ProfileOptions и проверка
├── Engine/            # AuditScoring, SiteBlockers, DocumentProfiles, AuditRunner
├── Data/              # ResultScope.Profile, миграция ResultProfiles
├── Reporting/         # экспорт
└── Backoffice/        # ProfilesController, DTO, Client

tests/{Unit,Integration,E2E}/
```

**Structure Decision**: существующая структура сохраняется, новых проектов нет.
