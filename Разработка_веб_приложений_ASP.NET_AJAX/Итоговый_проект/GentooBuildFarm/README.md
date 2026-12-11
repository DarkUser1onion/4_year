# Gentoo Build Farm

Веб-панель репозитория Gentoo и сборочной фермы на ASP.NET Core / .NET 10. Приложение принимает ZIP-архивы или папки с деревом ebuild, валидирует их структуру и метаданные, хранит исходные файлы и регистрирует версии пакетов.

**Важно:** Веб-сервер **никогда не исполняет** ebuild-файлы. Реальные сборки выполняются отдельными изолированными worker-агентами.

## Возможности

- Загрузка ebuild через ZIP или папку
- Валидация Manifest и metadata.xml
- Извлечение метаданных (EAPI, LICENSE, KEYWORDS, IUSE, DEPEND, BDEPEND, RDEPEND, PDEPEND)
- Draft/Published workflow для версий
- Подписки на пакеты
- Уведомления о публикации
- Очередь сборок с приоритетами
- Worker API для изолированных агентов
- SignalR real-time обновления
- Полное управление пользователями

## Требования

- .NET SDK 10
- SQLite (входит в комплект)

## Установка и запуск

```bash
cd GentooBuildFarm
dotnet run
```

Приложение запустится на `http://localhost:5000`.

**Production:** Задайте обязательные переменные окружения:
- `Jwt:Key` — base64-encoded 32+ байта
- `Worker:Token` — сильный секретный токен

## Структура проекта

```
GentooBuildFarm/
├── Controllers/        # REST API (Auth, Builds, Packages, Worker)
├── Data/              # EF Core, миграции, seed
├── Hubs/              # SignalR hub
├── Models/            # Модели данных
├── Pages/             # Razor Pages (UI)
├── Services/          # Бизнес-логика
├── appsettings.json   # Конфигурация
└── wwwroot/           # Статические файлы
```

## Документация

- [Пользовательское руководство (RU)](USER_GUIDE_RU.md)

## Безопасность

- ebuild читаются как текст (никакого исполнения shell)
- Path traversal защита для всех файловых операций
- JWT-аутентификация для API и SignalR
- Роли: Admin, Maintainer, Builder, User
- Worker API защищён статическим токеном
- Antiforgery защита для Razor Pages

## Работа с ebuild

### Структура пакета

```
category/
└── package/
    ├── Manifest
    ├── metadata.xml
    ├── package-1.0.ebuild
    └── files/
        └── patches...
```

### Загрузка

1. Войдите как `Maintainer` или `Admin`
2. Откройте `/Repository/Upload`
3. Загрузите ZIP или выберите папку

### Публикация

- При загрузке: флажок «Опубликовать сразу»
- Отдельно: кнопка «Опубликовать версию» на странице пакета

## Worker API

Для подключения реального worker-агента:

1. Задайте `Worker:Token` в `appsettings.json`
2. Отправьте HTTP-запросы на `/api/v1/worker/*`
3. Скачайте ebuild через `/api/v1/worker/tasks/{id}/archive`
4. Выполните сборку в изолированной среде
5. Отправьте результат через `/api/v1/worker/complete`

См. `test-worker.py` в корне проекта для примера.

## Конфигурация

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Data Source=gentoo-build-farm.db"
  },
  "Jwt": {
    "Issuer": "GentooBuildFarm",
    "Audience": "GentooBuildFarmClients",
    "Key": "base64-encoded-secret"
  },
  "Worker": {
    "Token": "strong-secret"
  },
  "AllowedHosts": "*"
}
```

## Разработка

- Swagger: `http://localhost:5000/swagger` (Development)
- База: `gentoo-build-farm.db` (SQLite)
- Файлы: `App_Data/Repository/`

**Не коммитьте** секреты, базу и `App_Data`.

## Лицензия

Учебный проект.
