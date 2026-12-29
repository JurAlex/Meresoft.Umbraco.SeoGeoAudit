# Quickstart

```bash
npm ci
dotnet build Meresoft.Umbraco.SeoGeoAudit.slnx
dotnet test tests/Unit
dotnet test tests/Integration
```

| Сценарий | Ожидание |
|---|---|
| Страница с 404 есть в sitemap, на неё ссылаются все страницы | одно замечание `tech.http.page-status` |
| Битая ссылка на 10 страницах | 10 замечаний, один `HEAD` и один `GET` |
| Ссылка на другой сайт | ни одного запроса к нему |
| Canonical на перенаправление | замечание `tech.canonical.target`, `tech.canonical.self` неприменима |
| Исправный сайт | ни одного лишнего запроса от статуса и canonical |

Правила: [../../docs/checks.md](../../docs/checks.md), владельцы замечаний: [research.md](research.md).
