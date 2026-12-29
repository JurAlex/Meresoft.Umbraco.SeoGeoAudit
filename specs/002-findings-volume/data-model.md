# Data Model

## ResultScope (`SeoGeoAuditResultScopes`)

| Поле | Тип | Смысл |
|---|---|---|
| `DocumentType` | `nvarchar(255) NULL` | псевдоним типа документа; пусто для общих и старых строк |
| `TemplateId` | `int NULL` | шаблон страницы на момент аудита |

Миграция `ResultTemplates`: два столбца и индекс, если его пользу подтвердят измерения.

## Violations (JSON в `DetailsJson`)

| Поле | Смысл |
|---|---|
| `total` | сколько найдено |
| `complete` | `false`, если поиск остановлен лимитом или сбоем |
| `items[]` | не больше 50: `target` до 500 знаков, необязательный `note` до 200 |

Повтор одной пары `target` и `note` считается один раз.

## Problem (только чтение)

Ключ: `CheckId`, `Status` (`Failed` или `Error`), `Severity`, `Category`. Поля: число мест, причина, до 20 сочетаний типа и шаблона (`affected`, `checked`).
