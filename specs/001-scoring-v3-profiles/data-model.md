# Data Model

## Перечисления

| Тип | Новое значение | Смысл |
|---|---|---|
| `AuditSeverity` | `Recommendation = 3` | вес 0, приоритет `R` |
| `AuditStatus` | `NotApplicable = 4` | вне оценки, покрытия и общего числа проверок |

## AuditMetrics (JSON в `SeoGeoAuditRuns.ScoreMetricsJson`)

| Поле | Тип | В старом JSON |
|---|---|---|
| `Version` | int, новые прогоны = 3 | 2 |
| `RecommendationCount` | int | 0 |
| `Blockers` | `ScoreBlocker[]` | пусто |
| `Capped` | bool: закрыты все сайты прогона | false |
| `Score.NotApplicable` | int | 0 |

`ScoreBlocker`: `SiteId`, `Reason` (`Unavailable`, `RobotsDisallowAll`, `NoindexEverywhere`), `Cap` = 30.
Потолок действует на Overall, SEO и GEO; оценки категорий не меняются. Для снимка сайта — если закрыт этот сайт.

## ResultScope

`Profile nvarchar(50) NULL` — имя профиля для строк страниц; `NULL` в старых и общих строках.

## ProfileOptions

- `DocumentTypes`: alias типа документа → имя профиля.
- `Definitions`: имя → `Exclude` (ID проверок) и `Thresholds` (имя порога → целое число).
- Имена и alias не зависят от регистра. `Exclude` готового профиля заменяется, если задан.
- Проверка: профиль существует; имя не длиннее 50; ID известен и относится к странице; порог известен и неотрицателен; минимум меньше максимума.

## AuditSetting

Ключ `Profiles.<alias>`, значение — имя профиля в JSON. Порядок выбора: Settings → файл → `default`.
