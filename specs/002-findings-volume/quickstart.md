# Quickstart

```bash
npm ci
dotnet build Meresoft.Umbraco.SeoGeoAudit.slnx
dotnet test tests/Unit
dotnet test tests/Integration
# Настоящий SQL Server: отдельный одноразовый контейнер, см. docs/testing.md
SEOGEO_SQLSERVER="Server=127.0.0.1,14341;..." dotnet test tests/Integration --filter SqlServer
SEOGEO_SQLSERVER="..." dotnet run --project tests/Load -c Release -- --report-rows 1000000
dotnet run --project tests/Load -c Release -- --pages 10000
```

| Сценарий | Ожидание |
|---|---|
| Семь картинок без alt | одно замечание, семь адресов |
| Проверка не проходит на всех страницах шаблона | одна строка, причина `Template` |
| Экспорт 1 млн строк | прирост памяти до 50 МБ |
| Сравнение двух прогонов по 1 млн строк | прежние числа, прирост памяти до 50 МБ |

Форматы: [contracts/api.md](contracts/api.md), поля: [data-model.md](data-model.md).
