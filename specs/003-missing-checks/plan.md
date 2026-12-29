# Implementation Plan: Недостающие проверки ссылок, статусов и canonical

**Branch**: `003-missing-checks` | **Date**: 2026-12-29 | **Spec**: [spec.md](spec.md)

## Summary

Три проверки уровня страницы: `tech.http.page-status`, `onpage.links.broken-internal`,
`tech.canonical.target`. Прогон знает, какие страницы и какими проверками он оценивает, поэтому одна
причина даёт одно замечание. Адреса ссылок запрашиваются по одному разу через общий ограничитель
частоты. Обоснования: [research.md](research.md).

## Technical Context

**Language/Version**: C# / .NET 10, TypeScript 5.9

**Primary Dependencies**: Umbraco 17, AngleSharp; новых нет

**Storage**: без изменений схемы; перечень битых ссылок хранится как `Violations` из 002

**Testing**: xUnit (`tests/Unit`, `tests/Integration`), Playwright, `tests/RealHost` на одноразовом Umbraco

**Target Platform**: сервер ASP.NET Core с Umbraco 17

**Project Type**: пакет-плагин

**Performance Goals**: сайт из 119 страниц — не больше 5 минут дополнительно

**Constraints**: до 4 одновременных запросов и 40 запросов в секунду на хост; только адреса того же хоста

**Scale/Scope**: до 10 000 страниц; 99 проверок

## Constitution Check

| Принцип | До проектирования | После |
|---|---|---|
| I. Надёжность прежде новинок | Да: этапы 1–3 готовы | Да: проверка ссылок не может сорвать аудит по времени |
| II. Одно обоснованное замечание | Главный риск: пересечение с 4xx/5xx, цепочкой и canonical | Да: таблица владельцев в [research.md](research.md) R2 |
| III. Версия оценки | Да, с обоснованием | v3 не выпущена и выходит вместе с проверками; иначе нужна v4 (R7) |
| IV. Тест до исправления | Да | Да: три сценария на проверку и сценарии прогона |
| V. Только чтение, без утечек | Да: `HEAD` и `GET` без данных входа | Да: другие хосты не запрашиваются |

Отступлений нет. Новых настроек нет.

## Project Structure

```text
src/Meresoft.Umbraco.SeoGeoAudit/
├── Engine/RunScope.cs                       # что и о каких страницах сообщает прогон
├── Engine/LinkProbes.cs                     # ответы адресов ссылок
├── Engine/{PageContentCache,AuditRunCache,AuditRunner,CheckScopes,FindingClassification}.cs
├── SeoGeoAuditService.cs                    # одна строка в AuditPageAsync
├── Checks/Technical/{HttpPageStatusCheck,CanonicalTargetCheck,CanonicalTarget}.cs
├── Checks/Technical/{HttpStatus4xx,HttpStatus5xx,HttpRedirectChain,CanonicalSelf}Check.cs
├── Checks/OnPage/LinksBrokenInternalCheck.cs
└── Backoffice/Client/en-US.ts
tools/GenerateChecksDoc/Program.cs → docs/checks.md
tests/{Unit,Integration,E2E,UmbracoHost}/
```

**Structure Decision**: структура сохраняется, новых проектов нет.
