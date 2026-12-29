# Экспорт

- **CSV**: в конец добавлены `Profile` и `ScoreLimits` (`<siteId>:<reason>` через `;`). Прежние столбцы на своих местах.
- **JSON**: `metrics.Blockers`, `metrics.Capped`, `metrics.RecommendationCount`; `Profile` в `contexts`.
- **Markdown**: причина ограничения под оценкой; отдельные разделы `Recommendations` и `CMS diagnostics`.
