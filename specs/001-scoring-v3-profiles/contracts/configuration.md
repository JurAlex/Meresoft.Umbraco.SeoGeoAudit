# Конфигурация

```json
{ "Meresoft": { "SeoGeoAudit": { "Profiles": {
  "DocumentTypes": { "contactPage": "contact" },
  "Definitions": {
    "landing": { "Exclude": ["content.faq.block"], "Thresholds": { "MinContentWords": 150 } }
  }
} } } }
```

Готовые профили:

| Профиль | Не применяются |
|---|---|
| `default`, `article` | ничего |
| `product`, `home` | `content.author.present`, `content.author.schema`, `content.published-date`, `content.updated-date`, `content.freshness`, `content.faq.block`, `content.question-headings`, `content.citations`, `geo.quotes.data-backed`, `geo.topic-depth` |
| `listing`, `contact` | то же и `content.thin` |

Неверное значение останавливает запуск с сообщением, где оно названо.
