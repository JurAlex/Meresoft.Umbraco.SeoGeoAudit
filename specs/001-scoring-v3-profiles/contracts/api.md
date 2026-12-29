# API

База: `/umbraco/management/api/v1/seogeoaudit`.

## Профили (право Settings)

- `GET /settings/profiles` → `{ types: string[], profiles: [{ name, exclude, thresholds }], file: {alias: profile}, saved: {alias: profile} }`
- `PUT /settings/profiles?type=<alias>&profile=<name>` → 204. Пустой `profile` удаляет сохранённое значение. Неизвестный тип или профиль → 400 с неверным значением. Без права → 403.

## Изменения ответов

- `priorityCounts`: `[P1, P2, P3, errors, recommendations]` везде; пятый элемент новый.
- `metrics`: `recommendationCount`, `blockers[]`, `capped`; `scoreVersion` = 3 у новых прогонов.
- Результат: `profile`, `diagnostic`; `priority` может быть `R`, `status` — `NotApplicable`, `severity` — `Recommendation`.
- `GET /runs/{id}/results?target=Recommendation` — невыполненные рекомендации. `Umbraco` и `Developer` их не содержат.
- `GET /page/{id}`: `profile`.
