# Муркет — интернет-магазин товаров для котов

Приложение интернет-магазина: Angular-клиент и бэкенд на ASP.NET Core,
работающие вместе по контракту REST API `/api/v1`. Клиент ходит в API через
`HttpClient`; аутентификация — JWT в httpOnly-cookie (access 15 мин +
refresh 7 дней). Данные живут в PostgreSQL (как в 4-й лабораторной);
тема этой лабораторной — CI/CD: автоматические проверки в GitHub Actions
и деплой в Amvera (раздел «CI/CD»).

Репозиторий разделён на две части: `src/client` — Angular-приложение
(клиент), `src/api` — бэкенд (ASP.NET Core, .NET 10; подробности — в
[README](src/api/README.md) каталога и в спецификации системы из 1-й
лабораторной — `shop-specification.md`, ветка `1lab`).

## Стек

Клиент:

- Angular 20+, standalone-компоненты, TypeScript strict
- SCSS, единственный брейкпоинт проекта — **768px** (граница мобильной вёрстки)
- PrimeNG 20+ с кастомным пресетом Муркета на `@primeuix/themes` (только
  светлый режим) и primeicons
- Русская локаль: `LOCALE_ID = ru`, `registerLocaleData(localeRu)`, русские
  переводы встроенных текстов PrimeNG (`core/config/primeng-ru.ts`)
- Тесты: Karma + Jasmine (ChromeHeadless; если Chrome не установлен —
  автоматически Edge, см. `karma.conf.js`)

Бэкенд (`src/api`, .NET 10):

- REST API с версионированием в пути `/api/v1`, единый конверт ошибок
  `{message, errors?}`
- Аутентификация: JWT в httpOnly-cookie, PBKDF2-хэширование паролей,
  rate-limiting входа и восстановления доступа; вход — по логину, email
  или телефону (нормализация `+7…`)
- Хранилище: **PostgreSQL 16** — EF Core (Npgsql) для пользователей,
  справочников каталога, корзин, адресов, промокодов и токенов;
  репозиторий заказов — на «сыром» ADO.NET (`NpgsqlCommand`/
  `NpgsqlDataReader`); схема создаётся SQL-скриптами
  [`src/api/db/`](src/api/db/README.md), все репозитории и контроллеры
  асинхронны. Для тестов без БД те же репозитории имеют реализацию в памяти
  процесса (`Database__InMemory=true`)
- Health-check `GET /health`; Swagger UI — только в Development
- Тесты: xUnit — юнит-тесты (`src/api/MurketApi.Tests`) и серверные
  интеграционные зоны (`tests/integration/B-01…B-23`): HTTP-контракты
  `/api/v1` через WebApplicationFactory на хранилище в памяти, без БД;
  зона B-23 — на настоящей PostgreSQL (транзакции и каскады схемы напрямую
  SQL). Зоны B-17 и B-18 — клиентские (Angular, Karma)
- CI/CD: GitHub Actions (юнит-тесты, обязательные checks для PR, ручной
  деплой) и Amvera (сборка образа по `Dockerfile`, выкат одного
  контейнера)

## Установка и запуск

Требуется Node.js LTS (20.19+ или 22.12+) и npm, Chrome или Edge (для
unit-тестов в ChromeHeadless), .NET SDK 10.0, PostgreSQL 16 (для приложения;
из тестов база нужна только зоне B-23).

### Подготовка базы данных (однократно)

Роль, база, схема 3НФ и демо-данные применяются SQL-скриптами из
[`src/api/db/`](src/api/db/README.md):

```bash
psql -h 127.0.0.1 -p 5432 -U postgres -d postgres -f src/api/db/01_database.sql
psql -h 127.0.0.1 -p 5432 -U murket -d murket -f src/api/db/02_schema.sql
psql -h 127.0.0.1 -p 5432 -U murket -d murket -f src/api/db/03_seed_demo.sql
```

### Режим разработки (два процесса)

```bash
dotnet run --project src/api/MurketApi     # бэкенд: http://localhost:5080
npm install                                # зависимости клиента (первый запуск)
npm start                                  # клиент: http://localhost:4200
```

`ng serve` проксирует `/api` и `/health` на бэкенд
(`src/client/proxy.conf.json`). Приложение открывается по адресу
**http://localhost:4200** (гость попадает на экран входа; после входа
покупатель — в каталог, менеджер — в раздел «Управление»).

### Production-режим (один процесс)

Клиент собирается и раздаётся бэкендом из `wwwroot` (подробности — в
[README](src/api/README.md) каталога `src/api`):

```bash
npm run build
mkdir -p src/api/MurketApi/wwwroot
cp -r dist/murket/browser/. src/api/MurketApi/wwwroot/
dotnet run --project src/api/MurketApi     # всё вместе: http://localhost:5080
```

Прочие команды клиента:

```bash
npm test             # тесты клиента (Karma + Jasmine, ChromeHeadless/Edge)
npm run test:ci      # то же одним прогоном — так их запускает CI
npm run lint         # ESLint: TypeScript и шаблоны Angular
npm run format       # Prettier: форматирование (format:check — только проверка)
npm run build        # production-сборка (ng build --configuration production)
npm run watch        # пересборка разработки при изменениях
```

Тесты бэкенда без БД — юнит-тесты и серверные зоны работают на хранилище в
памяти (`Database__InMemory=true`), каждая зона получает собственное пустое
хранилище, которое наполняет сид:

```bash
dotnet test src/api/MurketApi.sln                     # юнит-тесты бэкенда
dotnet test tests/integration/B-01                    # одна зона (пример)
dotnet test tests/integration/B-16                    # профиль, смена пароля, адреса
```

Исключение одна: зона B-01 проверяет раздачу статики клиента и SPA-fallback,
поэтому ей нужен собранный клиент в `src/api/MurketApi/wwwroot`
(production-режим выше) — в CI его туда кладёт джоба `integration-zones`.
Там же `EnvironmentSettingsTests` стартует приложение по настоящим переменным
окружения процесса (без значений, подложенных фабрикой тестов) — так
проверяется, что настройки доходят из окружения, как в контейнере.

Зона **B-23** — единственная, которой нужна PostgreSQL: она подключается к
`127.0.0.1:5434` (порт service-контейнера CI), сама применяет идемпотентные
`02_schema.sql` и `03_seed_demo.sql` и напрямую SQL проверяет транзакции и
каскады схемы. Локально для неё поднимают отдельный экземпляр на порту 5434
(команды — в [`src/api/db/README.md`](src/api/db/README.md); точка
подключения переопределяется переменной `MurketB23__ConnectionString`):

```bash
dotnet test tests/integration/B-23                    # нужна PostgreSQL на 5434
dotnet test tests/integration/MurketIntegration.slnx  # все серверные зоны разом
```

Каталоги зон: `tests/integration/B-01…B-23`, по одной на батч кейсов.
B-17 и B-18 — Angular-зоны клиента (спеки лежат рядом с компонентами, в
каталогах зон — описание), выполняются общим прогоном Karma.

## CI/CD (GitHub Actions + Amvera)

Три этапа, каждый — свой воркфлоу в
[`.github/workflows/`](../.github/workflows/) в корне репозитория.
GitHub Actions читает воркфлоу только из корня, а код приложения лежит в
каталоге `6lab/` — поэтому пути в джобах начинаются с `6lab/`.

| Этап | Воркфлоу | Триггер | Что происходит |
| --- | --- | --- | --- |
| 1. Юнит-тесты | `unit.yml` | пуш любой ветки | `client-unit` — Karma-тесты клиента (ChromeHeadless), `api-unit` — xUnit-тесты API; оба in-memory, без БД |
| 2. Проверки PR | `pr-checks.yml` | pull request в `main` | этап 1 (переиспользуется через `workflow_call`) + интеграционные зоны + линтеры |
| 3. Деплой | `deploy.yml` | только ручной запуск | `db-schema` → `push-amvera`: схема БД, затем push снапшота ветки в Amvera |

> В задании основная ветка названа `master`; в этом репозитории основная ветка
> GitHub называется `main` — триггер и branch protection настроены на неё.
> Ветка `master` — отслеживаемая ветка репозитория Amvera.

### Этап 2: обязательные checks

| Джоба | Что проверяет | База данных |
| --- | --- | --- |
| `unit / client-unit`, `unit / api-unit` | этап 1 — `unit.yml`, подключён через `workflow_call` (джобы вложенного воркфлоу GitHub записывает с префиксом `unit /`) | не нужна |
| `integration-zones` | серверные зоны B-01…B-16, B-19…B-22 — цикл `dotnet test` по csproj зон; перед прогоном кладёт сборку клиента в `wwwroot` (зона B-01 проверяет статику клиента и SPA-fallback) | не нужна: хранилище в памяти |
| `integration-b23` | зона B-23 — транзакционность оформления, снимки заказов, каскады схемы; схему и демо-данные применяют идемпотентные `02_schema.sql` + `03_seed_demo.sql` | service-контейнер `postgres:16`, хостовый порт 5434 |
| `lint-client` | ESLint (код и шаблоны Angular), Prettier, прод-сборка | не нужна |
| `lint-api` | `dotnet format --verify-no-changes` — приложение и зоны | не нужна |

Строка подключения зоны B-23 захардкожена под service-контейнер
(`Host=127.0.0.1;Port=5434;Database=murket;Username=murket;Password=murket`),
поэтому контейнер публикует порт 5434. Angular-зоны B-17 и B-18 — спеки
клиента, они входят в общий прогон Karma, то есть выполняются в джобе
`client-unit`.

**Branch protection.** Имена джоб — имена статусов: в настройках репозитория
(Settings → Branches → Add branch protection rule, ветка `main`) включить
_Require status checks to pass before merging_ и отметить шесть статусов
воркфлоу `pr-checks`: `unit / client-unit`, `unit / api-unit`,
`integration-zones`, `integration-b23`, `lint-client`, `lint-api` (префикс
`unit /` GitHub добавляет джобам переиспользуемого этапа 1). Статусы
`client-unit` и `api-unit` без префикса ставит отдельный запуск `unit` на пуш
ветки — их отмечать не нужно. Статусы появляются в списке после первого
запуска — поэтому сначала откройте PR и дождитесь зелёных checks. С правилом
PR нельзя слить, пока все checks не пройдены.

Линтеры: клиент — ESLint (angular-eslint + typescript-eslint, включая
шаблоны) и Prettier (`.prettierrc.json`: printWidth 100, singleQuote);
API — `dotnet format` по `.editorconfig` (для C# отступ 4) для приложения
(`src/api`) и интеграционных зон (`tests/integration`).

### Деплой: один контейнер в Amvera

Образ собирает Amvera по [`Dockerfile`](Dockerfile) (конфигурация —
[`amvera.yml`](amvera.yml)) из корня репозитория Amvera: стадия node
собирает клиент → стадия dotnet sdk публикует API → runtime `aspnet:10.0`:
опубликованное приложение + сборка клиента в `wwwroot`; Kestrel слушает
80-й порт и отдаёт и `/api/v1`, и SPA.

Ручной запуск `deploy` (только `workflow_dispatch`) выполняет две джобы
по цепочке:

1. `db-schema` — применяет идемпотентные `02_schema.sql` и `03_seed_demo.sql`
   к управляемой PostgreSQL Amvera по внешнему SSL-хосту (`psql`,
   `sslmode=require`). `01_database.sql` не применяется: базу и роль создаёт
   сам сервис Amvera.
2. `push-amvera` — пушит снапшот выбранной ветки (содержимое каталога `6lab/`
   одним коммитом, без истории) в git-репозиторий Amvera, принудительно в
   отслеживаемую ветку `master`. Amvera пересобирает образ и выкатывает
   контейнер.

Разовая настройка:

1. В Amvera создать проект «Приложение» (способ загрузки — Git,
   отслеживаемая ветка `master`) и сервис PostgreSQL; для СУБД создать
   внешнее доменное имя (тип POSTGRES). Конфигурацию в интерфейсе Amvera не
   задавать — она приезжает в `amvera.yml` с первым push.
2. В проекте Amvera задать переменные окружения:
   - `Database__ConnectionString` — подключение к СУБД по внутреннему хосту
     `amvera-<user>-cnpg-<pg-project>-rw` (в Production валидатор требует
     явную строку подключения);
   - `Auth__JwtKey` — не менее 32 символов (в Production обязательна);
   - `Seed__AdminPassword`, `Seed__CustomerPassword` — собственные пароли
     (цифры, буквы и спецзнак): с незаданными или демо-значениями в
     Production приложение не стартует (SEC-001).
3. В GitHub (Settings → Secrets and variables → Actions) задать секреты для
   `deploy.yml`:

   | Секрет | Значение |
   | --- | --- |
   | `AMVERA_TOKEN` | токен доступа к git.amvera.ru либо пароль аккаунта Amvera: в документации Amvera push описан как логин и пароль учётной записи |
   | `AMVERA_USER` | имя пользователя Amvera |
   | `AMVERA_PROJECT` | имя проекта-приложения в Amvera |
   | `AMVERA_PG_HOST` | внешний хост PostgreSQL (`<project>-<user>.db-msk0.amvera.tech`), порт 5432 |
   | `AMVERA_PG_DB` | имя базы данных |
   | `AMVERA_PG_USER` | пользователь базы |
   | `AMVERA_PG_PASSWORD` | пароль базы |

4. Запустить воркфлоу: Actions → deploy → Run workflow; ветка с воркфлоу —
   `6lab`, в поле «Ветка или коммит» — что деплоить (по умолчанию `6lab`).
   После сборки приложение доступно на `https://<project>-<user>.amvera.io`;
   здоровье — `GET /health`.

## Демо-учётки и данные

Данные живут в PostgreSQL (применяются скриптами `src/api/db/`, сид
приложения при старте идемпотентен): изменения переживают перезапуск
процесса. В Development «письма» и «SMS» восстановления доступа не
отправляются: код выводится в журнал бэкенда с маркером `[DEV-EMAIL]`
(email) или `[DEV-SMS]` (телефон) — запуск `dotnet run` показывает его в
консоли.

### Демо-учётки

| Логин | Пароль | Роль | Данные |
| --- | --- | --- | --- |
| `customer` | `customer123` | покупатель | Анна Смирнова: профиль с телефоном, 2 адреса, корзина из 3 позиций, 3 заказа |
| `admin` | `admin123` | администратор | раздел «Управление»: товары, заказы, пользователи |

Логины/пароли сид-учёток и включение демо-набора настраиваются переменными
`Seed__AdminLogin`, `Seed__AdminPassword`, `Seed__CustomerLogin`,
`Seed__CustomerPassword`, `Seed__DemoData` (полная таблица переменных — в
[README](src/api/README.md) бэкенда).

Остальные данные сида: 5 категорий и 6 брендов, 41 товар (2 неактивных —
демо скрытых позиций каталога), 4 промокода (`МУР10` — −10 % от 1000 ₽,
`СКИДКА500` — −500 ₽ от 3500 ₽, `ПРОМО` — истёкший, `ЛИМИТ` — исчерпавший
лимит использований), 3 заказа (№1001–1003), следующий номер заказа — 1004.

## Схема данных

Схема PostgreSQL в третьей нормальной форме (3НФ): каждая неключевая
колонка зависит только от ключа своей таблицы; цены и остатки товаров
нигде не дублируются (корзина хранит только количество — цена подтягивается
из `products` при каждом чтении), счётчики товаров категорий и брендов
вычисляются (`COUNT`). Заказ и его позиции хранят намеренные снимки на
момент оформления (название, цена, адрес получения) — это исторические
факты заказа, а не дублирование справочников. Скрипты создания и описания —
[`src/api/db/`](src/api/db/README.md).

```mermaid
erDiagram
    users {
        uuid id PK
        text login "уникален ci: lower(login)"
        text email "уникален ci: lower(email)"
        text phone "уникален E.164, null допустим"
        text password_hash "PBKDF2"
        text full_name
        text role "customer | admin (CHECK)"
        timestamptz created_at
    }
    categories {
        uuid id PK
        text name "уникален"
    }
    brands {
        uuid id PK
        text name "уникален"
    }
    products {
        uuid id PK
        text sku "уникален ci: upper(sku)"
        text name
        text description
        uuid category_id FK
        uuid brand_id FK "null = без бренда"
        numeric price "CHECK >= 0"
        int stock "CHECK >= 0"
        text image_url
        numeric rating
        boolean is_popular
        boolean is_active "false = скрыт из каталога"
        timestamptz created_at
    }
    promos {
        uuid id PK
        text code "уникален ci: upper(code)"
        text type "percent | fixed (CHECK)"
        numeric value
        numeric min_subtotal
        timestamptz starts_at
        timestamptz ends_at
        int max_uses "null = без лимита"
        int used_count
        boolean is_active
    }
    addresses {
        uuid id PK
        uuid user_id FK
        text label "null допустим"
        text recipient
        text phone "E.164"
        text city
        text street
        text house
        text apartment "null допустим"
        text entrance "null допустим"
        text floor "null допустим"
        text intercom "null допустим"
        text postal_code "null допустим"
        boolean is_default
    }
    carts {
        uuid user_id PK "FK, одна корзина на пользователя"
        uuid promo_id FK "null = промокод не применён"
    }
    cart_items {
        uuid cart_user_id PK "FK"
        uuid product_id PK "FK"
        int quantity "CHECK > 0"
        timestamptz added_at
    }
    orders {
        uuid id PK
        int number "UNIQUE"
        uuid user_id FK
        text status "new | confirmed | delivered | cancelled (CHECK)"
        timestamptz created_at
        text recipient_name "снимок на момент оформления"
        text recipient_phone "снимок"
        text recipient_email "снимок, null допустим"
        text comment "null допустим"
        uuid promo_id FK "null = без промокода"
        numeric subtotal
        numeric discount
        text delivery_method "courier | pickup (CHECK)"
        numeric delivery
        numeric total
        text addr_city "снимок адреса доставки"
        text addr_street "снимок"
        text addr_house "снимок"
        text addr_apartment "снимок, null допустим"
        text addr_entrance "снимок, null допустим"
        text addr_floor "снимок, null допустим"
        text addr_intercom "снимок, null допустим"
        text addr_postal_code "снимок, null допустим"
    }
    order_items {
        uuid id PK
        uuid order_id FK
        uuid product_id FK "null = товар удалён"
        text name "снимок"
        text sku "снимок"
        numeric price "снимок"
        int quantity "CHECK > 0"
    }
    refresh_tokens {
        uuid id PK
        uuid user_id FK
        text token_hash "UNIQUE, SHA-256"
        timestamptz expires_at
        timestamptz revoked_at "null = жив"
        timestamptz created_at
    }
    recovery_codes {
        uuid id PK
        uuid user_id FK
        text contact "email или телефон E.164"
        text channel "email | phone (CHECK)"
        text code_hash "солёный SHA-256"
        timestamptz expires_at "10 минут"
        boolean used "true = использован или сгорел"
        int attempts "5-я ошибка гасит код"
        timestamptz created_at
    }
    password_reset_tokens {
        text token_hash PK "SHA-256 дайджест"
        uuid user_id FK
        timestamptz expires_at "15 минут"
        boolean used "true = использован"
        timestamptz created_at
    }

    categories     ||--o{ products             : "category_id"
    brands         ||--o{ products             : "brand_id ON DELETE SET NULL"
    users          ||--o{ addresses            : "user_id ON DELETE CASCADE"
    users          ||--|| carts                : "user_id ON DELETE CASCADE"
    users          ||--o{ orders               : "user_id"
    carts          ||--o{ cart_items           : "cart_user_id ON DELETE CASCADE"
    products       ||--o{ cart_items           : "product_id ON DELETE CASCADE"
    promos         ||--o{ carts                : "promo_id ON DELETE SET NULL"
    orders         ||--o{ order_items          : "order_id ON DELETE CASCADE"
    products       ||--o{ order_items          : "product_id ON DELETE SET NULL"
    users          ||--o{ refresh_tokens        : "user_id ON DELETE CASCADE"
    users          ||--o{ recovery_codes        : "user_id ON DELETE CASCADE"
    users          ||--o{ password_reset_tokens : "user_id ON DELETE CASCADE"
```

### Особенности демо-режима

- Тёмная тема фиксированно отключена (`darkModeSelector: false`) — макетами
  предусмотрена только светлая схема.
- В Production переменные `Seed__AdminPassword` и `Seed__CustomerPassword`
  обязательны и не могут совпадать с демо-значениями (guard старта,
  SEC-001 — см. README бэкенда).

## Структура каталогов

`src` состоит из двух частей: `src/client` — Angular-приложение (клиент),
`src/api` — бэкенд (ASP.NET Core, .NET 10).

Внутри `src/client/app` код располагается только в четырёх ветках; иные
отклонения недопустимы. Файлы бутстрапа сознательно разложены по тем же
веткам: маршруты и конфигурация — это «конфиг» (core), корневой компонент —
«оболочка» (layout).

```
(корень репозитория)
.github/workflows/        — CI/CD: unit.yml (юнит-тесты), pr-checks.yml (checks PR),
                            deploy.yml (деплой); лежат в корне — так читает GitHub Actions
6lab/                     — приложение (корень сборки Docker и Angular-проект)
    Dockerfile            — три стадии: клиент (node) → API (dotnet sdk) → runtime (aspnet:10.0)
    amvera.yml            — конфигурация контейнера Amvera (порт 80)
    eslint.config.cjs     — ESLint: angular-eslint + typescript-eslint, шаблоны Angular
    .prettierrc.json      — Prettier: printWidth 100, singleQuote
    .editorconfig         — отступы (C# — 4), читает dotnet format
src/client/app/core/      — сервисы (HttpClient, /api/v1) и конфигурация
    config/app.config.ts   — провайдеры бутстрапа (роутер, локаль, PrimeNG)
    config/app.routes.ts   — маршруты
    config/api.ts          — базовый префикс /api/v1
    config/primeng-ru.ts   — русские переводы PrimeNG
    config/theme.ts        — пресет темы Муркета (@primeuix/themes)
src/client/app/shared/    — валидаторы, модели, компоненты и пайпы, переиспользуемые между фичами
src/client/app/layout/    — оболочка приложения (шапка, футер, shell), guards, страницы 403/404
src/client/app/features/  — фичи: auth, catalog, cart, orders, profile, admin
    (внутри: pages и components каждой фички; *.spec.ts — спеки Karma,
     в том числе Angular-зоны B-17 и B-18)
src/api/                  — бэкенд: ASP.NET Core, REST API /api/v1 (см. src/api/README.md)
    MurketApi.Infrastructure/Persistence/ — репозитории PostgreSQL (EF Core, сырой SQL)
        InMemory/         — те же репозитории в памяти (тесты без БД)
src/api/db/               — SQL-скрипты БД: схема 3НФ, индексы, демо-данные
tests/integration/        — зоны: B-01…B-16, B-19…B-22 — серверные (xUnit, в памяти);
                            B-23 — серверная на PostgreSQL (транзакции, каскады, сид приложения);
                            B-17, B-18 — Angular-зоны (описания)
    TestKit/              — HTTP-контексты зон: ZoneApi (память), PostgresZoneApi (B-23),
                            EmptySchemaDatabase (пустая схема для проверки сида)
src/client/styles.scss    — глобальные стили
src/client/styles/        — SCSS-примеси: единственный брейкпоинт 768px
```

`src/client/main.ts`, `src/client/index.html` и `src/client/styles.scss` —
стандартные точки входа Angular CLI вне `src/client/app`.
