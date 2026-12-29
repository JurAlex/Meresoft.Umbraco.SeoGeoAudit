# Quickstart

```bash
npm ci
dotnet build Meresoft.Umbraco.SeoGeoAudit.slnx
dotnet test tests/Unit --no-build
dotnet test tests/Integration   # не входит в .slnx, собирается здесь
```

| Сценарий | Ожидание |
|---|---|
| Страница без H1 | одно замечание `onpage.h1.exists`, `onpage.h1.unique` = `NotApplicable` |
| robots.txt `User-agent: *` / `Disallow: /` | оценка ≤ 30%, причина рядом с ней |
| Не выполнены только рекомендации | 100% |
| Тип документа → `contact` в Settings | следующий прогон без замечаний об авторе и объёме, покрытие не снижено |
| Сравнение v2 и v3 | предупреждение, разрыв тренда |

Миграцию, живой Umbraco и интерфейс проверяют `tests/RealHost` и `tests/E2E` (см. `docs/testing.md`).
Форматы: [contracts](contracts/), поля: [data-model.md](data-model.md).
