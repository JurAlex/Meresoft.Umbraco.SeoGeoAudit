# Implementation Plan: Полные замечания и большие отчёты

**Branch**: `002-findings-volume` | **Date**: 2026-12-29 | **Spec**: [spec.md](spec.md)

## Summary

Проверки собирают до 50 нарушений в `DetailsJson`, не меняя статусов. Результат страницы запоминает
тип документа и шаблон, поэтому группировка по проблемам считается запросом `GROUP BY`. Экспорт пишет
в ответ по мере чтения, сравнение считает база. Сначала меняется экспорт, затем растёт `DetailsJson`.
Обоснования: [research.md](research.md).

## Technical Context

**Language/Version**: C# / .NET 10, TypeScript 5.9

**Primary Dependencies**: Umbraco 17, EF Core 10, AngleSharp, Lit; новых зависимостей пакета нет

**Storage**: SQL Server; одна миграция `ResultTemplates` (два столбца и индекс)

**Testing**: xUnit (`tests/Unit`, `tests/Integration` на EF InMemory), отдельные тесты на настоящем
SQL Server по переменной `SEOGEO_SQLSERVER`, Playwright, `tests/Load`

**Target Platform**: сервер ASP.NET Core с Umbraco 17, backoffice в браузере

**Project Type**: пакет-плагин с серверной частью и клиентом backoffice

**Performance Goals**: экспорт и сравнение 1 млн строк — не больше 50 МБ прироста памяти процесса

**Constraints**: статусы, оценка и покрытие не меняются; старые отчёты читаются

**Scale/Scope**: 10 000 страниц, около 750 000 результатов за прогон

## Constitution Check

| Принцип | До проектирования | После |
|---|---|---|
| I. Надёжность прежде новинок | Да: экспорт перестаёт грозить памяти сайта | Да: сбой экспорта виден получателю |
| II. Одно обоснованное замечание | Да: по-прежнему одно замечание на страницу и проверку | Да: вероятная причина опирается на долю страниц |
| III. Версия оценки | Да: статусы не меняются, версия остаётся v3 | Да: сбой после найденного нарушения сохраняет `Failed` |
| IV. Тест до исправления | Да: порядок в tasks.md | Да: запросы проверяются и на SQL Server |
| V. Только чтение, без утечек | Да: исключения только в серверный лог | Да |

Отступлений нет. Новых настроек нет.

## Project Structure

```text
specs/002-findings-volume/
├── plan.md, research.md, data-model.md, quickstart.md, tasks.md
└── contracts/api.md

src/Meresoft.Umbraco.SeoGeoAudit/
├── Engine/            # Violations, ProblemReport, AuditRunner (тип и шаблон)
├── Checks/            # сбор всех нарушений
├── Data/              # ResultScope, миграция ResultTemplates, RunComparison
├── Reporting/         # потоковая запись
└── Backoffice/        # ProblemsController, фильтры результатов, Client

tests/{Unit,Integration,E2E,Load}/
```

**Structure Decision**: структура сохраняется, новых проектов нет.
