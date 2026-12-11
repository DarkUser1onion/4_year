# Gentoo Build Farm

Веб-панель для управления репозиторием Gentoo пакетов и распределённой сборочной фермой на базе **ASP.NET Core 10 / .NET 10**.

Приложение принимает ebuild-архивы, валидирует метаданные, управляет очередью сборок и координирует изолированные worker-агенты. **Ключевой принцип:** веб-сервер никогда не исполняет ebuild-файлы — все сборки выполняются в песочнице на отдельных машинах.

---

## 🎯 Возможности

### Управление пакетами
- ✅ Загрузка ebuild через ZIP-архив или папку
- ✅ Валидация структуры (Manifest, metadata.xml, ebuild)
- ✅ Автоматическое извлечение метаданных (EAPI, LICENSE, KEYWORDS, IUSE, DEPEND, BDEPEND, RDEPEND, PDEPEND)
- ✅ Draft/Published workflow для версий пакетов
- ✅ Защита от path traversal (строгая валидация путей в ZIP)
- ✅ Ограничения размера (64 MiB на файл, 200 MiB на архив)

### Система сборок
- ✅ Очередь сборок с приоритизацией (Low / Normal / High)
- ✅ Автоматическое распределение между доступными worker'ами
- ✅ Фильтрация по архитектуре (например, amd64, arm64)
- ✅ Отслеживание статуса: Queued → Building → Success/Failed
- ✅ Полное логирование вывода сборки (до 200 KiB на задачу)
- ✅ Обнаружение отключённых worker'ов (heartbeat timeout 45 секунд)

### Worker API
- ✅ Регистрация worker'ов через heartbeat
- ✅ Автоматическое назначение задач по приоритету
- ✅ Потоковое логирование во время сборки
- ✅ Загрузка ZIP-архива ebuild
- ✅ Защита токеном с SHA256 хешированием (устойчивость к timing-атакам)

### Аутентификация и авторизация
- ✅ JWT-токены (4-часовое время жизни)
- ✅ Role-based access control: Admin, Maintainer, Builder, User
- ✅ Проверка прав собственности на пакеты
- ✅ CSRF-защита на Razor Pages
- ✅ Constant-time token comparison

### Уведомления и подписки
- ✅ Подписка на обновления пакетов
- ✅ Оповещения при публикации новых версий
- ✅ История уведомлений с статусом прочитано/не прочитано
- ✅ SignalR для real-time обновлений

### Пользовательский интерфейс
- ✅ Dashboard с показателями (в очереди, собирается, воркеры онлайн)
- ✅ Список пакетов с метаданными
- ✅ История сборок с логами
- ✅ Список подключённых worker'ов
- ✅ Профиль пользователя
- ✅ Панель администратора (управление пользователями, логи)

### REST API
- ✅ Swagger/OpenAPI документация (режим разработки)
- ✅ Endpoints для пакетов, сборок, аутентификации
- ✅ Worker API для распределённых агентов

---

## 📋 Технологический стек

| Компонент | Технология |
|-----------|-----------|
| **Framework** | ASP.NET Core 10.0 |
| **UI** | Razor Pages + HTML/CSS |
| **API** | RESTful с Swagger |
| **Real-time** | SignalR |
| **БД** | SQLite + EF Core 10 |
| **Аутентификация** | ASP.NET Identity + JWT |
| **Безопасность** | BouncyCastle (SHA256) |
| **Целевой фреймворк** | .NET 10 |
| **Nullable refs** | Включены |

---

## 🔒 Безопасность

### Реализованные защиты

1. **SQL Injection** ✅
   - Все запросы используют EF Core ORM (параметризованы)
   - Нет raw SQL, кроме schema patcher (с параметрами)

2. **Path Traversal** ✅
   - ZIP entries проверяются на `..` и абсолютные пути
   - `RepositoryStorage.TryMap()` использует `Path.GetFullPath()` и prefix check
   - Все файловые операции ограничены `App_Data/Repository/`

3. **XSS** ✅
   - Razor Pages автоматически экранируют вывод
   - Нет `@Html.Raw()` в шаблонах
   - Content Security Policy установлена

4. **CSRF** ✅
   - Antiforgery tokens на всех POST-формах
   - Проверка `X-CSRF-TOKEN` заголовка

5. **Timing Attacks** ✅
   - `CryptographicOperations.FixedTimeEquals` для token сравнения

6. **Security Headers** ✅
   - `X-Content-Type-Options: nosniff`
   - `X-Frame-Options: DENY`
   - `Content-Security-Policy: default-src 'self'`
   - `Referrer-Policy: strict-origin-when-cross-origin`

7. **Input Validation** ✅
   - Worker names валидированы regex
   - Размеры файлов ограничены
   - Количество entries в ZIP ограничено
   - Ebuild metadata обрезаны до 2 MiB

### Проведён аудит безопасности
- ✅ Проверка на SQL injection
- ✅ Проверка на XSS
- ✅ Анализ path traversal protection
- ✅ Верификация token validation
- ✅ Проверка logging на утечки secrets

**Результат:** 1 улучшение безопасности внесено (SQL injection hardening в SqliteSchemaPatcher)

---

## 📦 Требования

- **OS:** Linux, macOS, Windows
- **.NET SDK:** 10.0 или выше
- **SQLite:** встроена в .NET
- **Память:** минимум 512 MiB
- **Место на диске:** 100 MiB (+ место для пакетов)

---

## 🚀 Установка и запуск

### Development

```bash
cd GentooBuildFarm

# Запуск с автоматическим созданием БД
dotnet run

# Или в отдельном терминале с логами
dotnet run --configuration Debug
```

Приложение запустится на **http://localhost:5000**

### Production

1. **Установить переменные окружения:**
   ```bash
   export Jwt:Key="$(openssl rand -base64 48)"
   export Worker:Token="$(openssl rand -base64 32)"
   export ASPNETCORE_ENVIRONMENT="Production"
   ```

2. **Запустить приложение:**
   ```bash
   dotnet run --configuration Release
   ```

3. **Или через Docker:**
   ```dockerfile
   FROM mcr.microsoft.com/dotnet/runtime:10
   WORKDIR /app
   COPY bin/Release/net10.0/GentooBuildFarm ./
   ENV Jwt:Key="..."
   ENV Worker:Token="..."
   ENTRYPOINT ["dotnet", "GentooBuildFarm.dll"]
   ```

---

## 📁 Структура проекта

```
GentooBuildFarm/
├── Controllers/              # REST API endpoints
│   ├── AuthController.cs     # Login endpoint
│   ├── PackagesController.cs # Package CRUD
│   ├── BuildsController.cs   # Build history
│   ├── WorkerController.cs   # Worker agent API
│   └── PackagesV2Controller.cs
│
├── Services/                 # Business logic
│   ├── WorkerAgentService.cs       # Worker management
│   ├── BuildQueueService.cs        # Task scheduling
│   ├── PackageArchiveService.cs    # Ebuild upload & validation
│   ├── EbuildMetadataParser.cs     # Shell variable parsing
│   ├── JwtTokenService.cs          # Token generation
│   ├── PackageNotificationService.cs
│   ├── SubscriptionService.cs
│   ├── PackageRemovalService.cs
│   ├── BuildRunnerService.cs       # Background worker
│   └── ...
│
├── Data/                    # Database layer
│   ├── ApplicationDbContext.cs      # EF Core context
│   ├── DatabaseBootstrap.cs         # Schema initialization
│   ├── SqliteSchemaPatcher.cs       # Schema migrations
│   └── SeedData.cs                  # Initial data
│
├── Models/                  # Data entities
│   ├── Entities.cs          # AppUser, Package, Worker, BuildTask, Subscription
│   ├── RepositoryEntities.cs # PackageVersion, PackageVersionFile
│   └── ...
│
├── Pages/                   # Razor Pages UI
│   ├── Account/             # Login, Register, Logout
│   ├── Packages/            # Package listing & upload
│   ├── Builds/              # Build history & logs
│   ├── Workers/             # Worker status
│   ├── Admin/               # Admin panel
│   └── ...
│
├── Hubs/                    # SignalR real-time
│   └── BuildHub.cs          # Build status updates
│
├── wwwroot/                 # Static files
│   ├── css/site.css
│   └── js/site.js
│
├── Program.cs               # Application entry point & configuration
├── appsettings.json         # Configuration
├── GentooBuildFarm.csproj   # Project file
├── test-worker.py           # Python worker client example
├── create-admin.sh          # Admin user setup script
├── TESTING_REPORT.md        # Full testing results
└── USER_GUIDE_RU.md         # User manual (Russian)
```

---

## ⚙️ Конфигурация

### appsettings.json

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Data Source=gentoo-build-farm.db"
  },
  "Jwt": {
    "Issuer": "GentooBuildFarm",
    "Audience": "GentooBuildFarmClients",
    "Key": ""  // Заполнится автоматически в dev или из env в prod
  },
  "Worker": {
    "Token": ""  // Задать в PRODUCTION через env переменную
  },
  "Logging": {
    "LogLevel": {
      "Default": "Warning",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "AllowedHosts": "*"
}
```

### Переменные окружения (Production)

```bash
# ОБЯЗАТЕЛЬНЫЕ
Jwt:Key=<base64-encoded-secret-48-bytes>
Worker:Token=<strong-secret-token>

# ОПЦИОНАЛЬНЫЕ
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=https://+:443
Logging:LogLevel:Default=Information
AllowedHosts=example.com
```

---

## 🔌 Worker API

### Регистрация worker'а

```http
POST /api/v1/worker/heartbeat HTTP/1.1
X-Worker-Token: <token>
Content-Type: application/json

{
  "name": "builder-01",
  "architecture": "amd64"
}

Response: 200 OK
{
  "id": 1,
  "name": "builder-01",
  "architecture": "amd64",
  "status": "Idle"
}
```

### Получить задачу

```http
POST /api/v1/worker/claim HTTP/1.1
X-Worker-Token: <token>
Content-Type: application/json

{
  "workerName": "builder-01"
}

Response: 200 OK
{
  "taskId": 5,
  "packageId": 2,
  "category": "www-client",
  "packageName": "firefox",
  "version": "128.0",
  "ebuildFileName": "firefox-128.0.ebuild"
}

// Если нет задач:
Response: 204 No Content
```

### Добавить логи

```http
POST /api/v1/worker/log HTTP/1.1
X-Worker-Token: <token>
Content-Type: application/json

{
  "taskId": 5,
  "workerName": "builder-01",
  "line": ">>> unpack"
}

Response: 204 No Content
```

### Завершить сборку

```http
POST /api/v1/worker/complete HTTP/1.1
X-Worker-Token: <token>
Content-Type: application/json

{
  "taskId": 5,
  "workerName": "builder-01",
  "success": true,
  "exitCode": 0,
  "log": "Build output here...",
  "error": null
}

Response: 204 No Content
```

### Скачать ebuild-архив

```http
GET /api/v1/worker/tasks/5/archive?workerName=builder-01 HTTP/1.1
X-Worker-Token: <token>

Response: 200 OK (application/zip)
[ZIP с содержимым: category/package/files...]
```

Полный пример на Python: **`test-worker.py`**

```bash
python3 test-worker.py --server http://localhost:5000 --token <token>
```

---

## 🧪 Тестирование

### Build Status

```bash
$ dotnet build
✅ Build succeeded (0 errors)

$ dotnet build -c Release
✅ Build succeeded (0 errors)
```

### Runtime Tests

```bash
$ dotnet run
✅ http://localhost:5000/ responsive
✅ Database initialized
✅ Seed data loaded
✅ Homepage displays correctly
```

### Worker Protocol Tests

```bash
$ python3 test-worker.py --server http://localhost:5000 --token <token> --max-tasks 1
✅ Heartbeat: Register worker
✅ Claim: Receive build task
✅ Archive: Download ebuild ZIP
✅ Complete: Report success/failure
```

Полный отчёт о тестировании: **`TESTING_REPORT.md`**
- 20+ функциональных проверок ✅
- Аудит безопасности (SQL injection, XSS, CSRF, path traversal) ✅
- Performance review ✅
- Architecture assessment ✅

---

## 👥 Роли и права

| Роль | Загрузка ebuild | Публикация | Управление worker'ами | Управление пользователями |
|------|-----------------|-----------|----------------------|--------------------------|
| **Admin** | ✅ | ✅ | ✅ | ✅ |
| **Maintainer** | ✅ | ✅ | ✗ | ✗ |
| **Builder** | ✗ | ✗ | ✅ | ✗ |
| **User** | ✗ | ✗ | ✗ | ✗ |

---

## 📚 Документация

- **[USER_GUIDE_RU.md](USER_GUIDE_RU.md)** — Полное руководство пользователя (на русском)
- **[TESTING_REPORT.md](TESTING_REPORT.md)** — Отчёт о тестировании и результаты аудита безопасности
- **[test-worker.py](test-worker.py)** — Пример Python worker'а с полной документацией

---

## 🛠️ Разработка

### Debug режим

```bash
dotnet run --configuration Debug
# Swagger UI: http://localhost:5000/swagger
```

### Database

```bash
# Автоматическое создание БД при запуске
# Location: GentooBuildFarm/gentoo-build-farm.db

# Сброс БД (внимание: потеря данных!)
rm GentooBuildFarm/gentoo-build-farm.db
dotnet run  # Пересоздаст при запуске
```

### Добавление admin пользователя

```bash
bash create-admin.sh
# Интерактивный ввод email и пароля
```

### Git

```bash
# Не коммитить:
gentoo-build-farm.db       # БД
App_Data/                  # Пакеты
bin/, obj/                 # Артефакты сборки

# .gitignore уже настроен
```

---

## 🐛 Решение проблем

### Ошибка: "Jwt:Key must be configured"
**Решение:** Запустить в режиме разработки или задать переменную окружения
```bash
export Jwt:Key="$(openssl rand -base64 48)"
dotnet run
```

### Ошибка: "Worker:Token is not configured"
**Решение:** Задать токен для подключения worker'ов
```bash
export Worker:Token="my-secret-token"
```

### Worker не видит задачи
1. Проверить `Worker:Token` совпадает на server и worker
2. Проверить очередь пакетов (может быть пуста)
3. Проверить логи worker'а

### Не получается загрузить ebuild
1. Проверить структуру: `category/package/file.ebuild`
2. Убедиться, что есть `Manifest` и `metadata.xml`
3. Размер не превышает 200 MiB (или 64 MiB один файл)

---

## 📊 Статистика кода

- **Строк кода:** ~6,000 (C#)
- **Сервисы:** 12
- **Контроллеры:** 5
- **Модели:** 11 сущностей
- **Страницы:** 15 Razor Pages
- **Таблицы БД:** 11
- **Endpoints API:** 20+

---

## ⚖️ Лицензия

Учебный проект. Используется в образовательных целях.

---

## 🤝 Вклад и поддержка

Это завершённый учебный проект. Доступен для:
- ✅ Изучения архитектуры web-приложений
- ✅ Примера ASP.NET Core + SQLite
- ✅ Демонстрации распределённых систем (worker API)
- ✅ Référence implementation Gentoo Build Farm

---

**Версия:** 1.0  
**Дата:** 11 декабря 2026  
**Статус:** ✅ Протестировано и готово к использованию
