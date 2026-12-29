# Implementation Plan: Гигиена кода, сборка и выпуск

**Branch**: `004-release-hygiene` | **Date**: 2026-12-29 | **Spec**: [spec.md](spec.md)

## Summary

Код освобождается от автоисправлений, состояния прогона в `AuditDbContext` и веток для тестов. Один
объект `AuditDatabase` решает, можно ли работать с базой сайта; на него опираются API, планировщик,
миграции и диагностика. Все контроллеры получают общий базовый класс. Границы настроек описаны одной
таблицей. Версии фиксируются lock-файлами, проверка идёт в GitHub Actions, пакет ставится на чистый
сайт. Обоснования: [research.md](research.md).

## Technical Context

**Language/Version**: C# / .NET 10, TypeScript 5.9

**Primary Dependencies**: Umbraco 17, EF Core 10, Lit; новых зависимостей пакета нет

**Storage**: SQL Server; новых миграций нет

**Testing**: xUnit (`tests/Unit`, `tests/Integration`, SQL Server по `SEOGEO_SQLSERVER`), Playwright,
установка пакета на чистый Umbraco 17 с SQL Server и с SQLite

**Target Platform**: сервер ASP.NET Core с Umbraco 17; проверка в GitHub Actions на Linux

**Project Type**: пакет-плагин с серверной частью и клиентом backoffice

**Performance Goals**: полная проверка не дольше 20 минут

**Constraints**: статусы, оценка и покрытие не меняются; старые данные читаются

**Scale/Scope**: 101 реализация проверки меняется механически, 13 контроллеров

## Constitution Check

| Принцип | До проектирования | После |
|---|---|---|
| I. Надёжность прежде новинок | Да: этап убирает лишнее | Да: неподдерживаемая база не мешает сайту |
| II. Одно обоснованное замечание | Не затронут | Не затронут |
| III. Версия оценки | Да: расчёт не меняется, версия v3 | Да: проверяется прежними тестами |
| IV. Тест до исправления | Да: порядок в tasks.md | Да; механическое удаление проверяют сборка и прежние тесты |
| V. Только чтение, без утечек | Да: подключение Google только администратору | Да: CI без секретов, права только на чтение |

Отступлений нет. Новых настроек нет, у прежних появляются верхние границы.

## Project Structure

```text
.github/                 # workflows/ci.yml, dependabot.yml
Directory.Build.props, global.json, .nvmrc, **/packages.lock.json
src/Meresoft.Umbraco.SeoGeoAudit/
├── Data/                # AuditDatabase, ILeaseStore
├── Engine/              # RunState, AuditRunner, AuditScheduler, AuditMaintenance
├── Configuration/       # границы настроек
└── Backoffice/          # AuditControllerBase, сообщения 503 в Client
tests/{Unit,Integration,E2E}/
```

**Structure Decision**: структура сохраняется, новых проектов нет.
