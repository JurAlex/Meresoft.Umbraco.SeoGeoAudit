# Quickstart: проверка этапа

1. `dotnet restore --locked-mode && dotnet build --no-restore -warnaserror`
2. `dotnet test tests/Unit` и `dotnet test tests/Integration` (с `SEOGEO_SQLSERVER` — и на SQL Server).
3. `npm ci && npm audit && npx playwright test`
4. `dotnet pack src/Meresoft.Umbraco.SeoGeoAudit -c Release`; установить пакет на `dotnet new umbraco`:
   - SQL Server: таблицы созданы, раздел открыт, аудит завершён;
   - SQLite: сайт работает, раздел показывает причину, `/health` — `Unsupported`.
