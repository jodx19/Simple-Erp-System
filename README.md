# Simple ERP System

![.NET 9](https://img.shields.io/badge/.NET-9-512BD4)
![Angular 17](https://img.shields.io/badge/Angular-17-DD0031?logo=angular&logoColor=white)
![TypeScript](https://img.shields.io/badge/TypeScript-5.4-3178C6?logo=typescript&logoColor=white)
![SQL Server](https://img.shields.io/badge/SQL_Server-CC2927?logo=microsoftsqlserver&logoColor=white)
![Entity Framework Core](https://img.shields.io/badge/Entity_Framework_Core-9-512BD4)
![SignalR](https://img.shields.io/badge/SignalR-Real--time-512BD4)
![JWT](https://img.shields.io/badge/Auth-JWT-000000)
![Swagger](https://img.shields.io/badge/API_Docs-Swagger-85EA2D?logo=swagger&logoColor=black)
![xUnit](https://img.shields.io/badge/Tests-xUnit-512BD4)
![Jasmine](https://img.shields.io/badge/Tests-Jasmine_/_Karma-8A4182)

A full-stack ERP web application for small businesses, built with **Angular 17** and an **ASP.NET Core 9 Web API**. It covers orders, customers, suppliers, point of sale, inventory, reporting, role-aware AI assistance and user management in one dashboard, with real-time order updates through SignalR and automated backend and frontend tests.

## Screenshots

| Dashboard | Orders |
|---|---|
| ![Dashboard](screenshots/dashboard.png) | ![Orders](screenshots/orders.png) |

| Customers | Suppliers |
|---|---|
| ![Customers](screenshots/customers.png) | ![Suppliers](screenshots/suppliers.png) |

| Point of sale | Inventory |
|---|---|
| ![POS](screenshots/pos.png) | ![Inventory](screenshots/inventory.png) |

| Swagger API docs |
|---|
| ![Swagger](screenshots/swagger-api.png) |

## Features

The Angular routes and the API controllers cover these modules:

- **Dashboard** and **reports**: business overview with KPI cards and charts (Chart.js / ng2-charts); recent transactions for Admin/Manager; sales-by-date reports through the Reports API
- **Orders**: create and manage orders with order items; order list with search, status/payment/date-range filters and a details drawer; live order updates through a SignalR hub (`/hubs/orders`)
- **Customers** and **Suppliers**: customer (CRM) and supplier (SRM) records
- **POS**: point-of-sale screen with product search/barcode scan, cart quantity controls, payment methods, order notes and server-validated checkout
- **Products and inventory**: products, categories, stock levels, product activation and stock adjustments
- **Activity logs and audit logs**: record of user and system actions
- **Settings**: company settings
- **Users and roles**: Team Management with three roles (Admin, Manager, Employee), role changes, account activation/suspension and account-disabled handling
- **Authentication and authorization**: registration and login with JWT bearer tokens and ASP.NET Core Identity; role guards and HTTP interceptors for token injection, loading state, error handling and session deactivation (401 logs out, 403 preserves the session)
- **AI assistant**: embedded role-aware chat widget backed by a database snapshot, strict `RoleGuide` UI/workflow grounding, deterministic local fallback and Gemini / OpenAI-compatible provider support
- **Error handling**: middleware for exceptions and database concurrency conflicts, plus health checks
- **Automated tests**: xUnit backend tests (EF Core InMemory) and Jasmine/Karma Angular unit tests

## Tech stack

| Layer | Technology |
|---|---|
| Frontend | Angular 17, Angular Material and CDK, SCSS, TypeScript, RxJS, Chart.js (ng2-charts), jsPDF, SignalR client, jwt-decode |
| API client | Generated with NSwag (`nswag.json`) |
| Backend | ASP.NET Core 9 Web API, C# 13 / .NET 9, Entity Framework Core 9, ASP.NET Core Identity |
| AI provider | HttpClientFactory, Gemini and OpenAI-compatible chat completion providers, deterministic database-backed fallback |
| Database | SQL Server |
| Auth | JWT bearer, ASP.NET Core Identity, BCrypt.Net-Next |
| Real time | ASP.NET Core SignalR (`/hubs/orders`, group `orders:management`) |
| API docs | Swagger / OpenAPI (Swashbuckle) |
| Testing | xUnit + EF Core InMemory (backend), Jasmine + Karma + ChromeHeadless (frontend) |

### Frontend technologies

| Technology | Version | Used for |
|---|---|---|
| Angular (core, common, forms, router, animations, compiler, platform-browser) | ^17.3.0 | Standalone-component SPA, routing, forms and change detection |
| TypeScript | ~5.4.0 | Typed application code |
| RxJS | ~7.8.0 | HTTP, routing and SignalR event streams |
| Zone.js | ~0.14.0 | Angular change-detection zone |
| Angular Material + Angular CDK | ^17.3.0 | Tables, dialogs, drawers, menus, forms, snackbars, layout and responsive breakpoints |
| SCSS | Angular CLI bundled | Material theme and component styling |
| Chart.js + ng2-charts | ^4.5.1 / ^5.0.4 | Dashboard revenue, inventory-flow, order-status and sparkline charts |
| @microsoft/signalr | ^10.0.0 | Typed client connection to the order hub with automatic reconnect and JWT `accessTokenFactory` |
| jwt-decode | ^4.0.0 | Client-side JWT claim/role reading for guards and UI visibility |
| jsPDF | ^4.2.0 | Client-side PDF document generation dependency |
| tslib | ^2.6.0 | TypeScript runtime helpers |
| NSwag | ^14.6.3 | Generates `src/app/core/api/erp.api.ts` from the API OpenAPI document |
| Angular CLI + @angular-devkit/build-angular + @angular/compiler-cli | ^17.3.0 | Dev server, builds, type checking and test builder |
| Jasmine + Karma + karma-jasmine + karma-chrome-launcher + karma-coverage + karma-jasmine-html-reporter | ~5.1 / ~6.4 / ~5.1 / ~3.2 / ~2.2 / ~2.1 | Frontend unit tests in ChromeHeadless |
| @types/jasmine + @types/node | ~5.1.0 / ^20.0.0 | Type definitions for tests and Node tooling |
| favicons | ^7.2.0 | Favicon generation tooling |
| Node.js + npm | Node.js 20+ recommended | Package management and Angular CLI runtime |

### Backend technologies

| Technology | Version | Used for |
|---|---|---|
| ASP.NET Core Web API | .NET 9 (`net9.0`) | REST controllers, dependency injection, middleware pipeline |
| C# | Nullable + implicit usings enabled | Backend application code |
| Entity Framework Core | 9.0.0 (`Microsoft.EntityFrameworkCore.SqlServer`, `Design`) | ORM, migrations, SQL Server access and concurrency tokens |
| EF Core InMemory | 9.0.23 (test project) | Isolated database for backend unit tests |
| Microsoft SQL Server | External database | Persistent ERP data |
| ASP.NET Core Identity (`Microsoft.AspNetCore.Identity.EntityFrameworkCore`) | 9.0.0 | Users, roles and password hashing with integer keys |
| BCrypt.Net-Next | 4.1.0 | Password hashing support |
| JWT Bearer (`Microsoft.AspNetCore.Authentication.JwtBearer`) + `System.IdentityModel.Tokens.Jwt` | 9.0.0 / 8.16.0 | Token validation and issuing; SignalR query-string token support |
| ASP.NET Core SignalR | Built into ASP.NET Core 9 | `OrderHub` real-time management group broadcasts (`NewOrderReceived`) |
| Swashbuckle.AspNetCore + Microsoft.AspNetCore.OpenApi | 6.6.2 / 9.0.11 | Swagger UI and OpenAPI endpoint documentation |
| ASP.NET Core Health Checks | Built into ASP.NET Core 9 | `/health` endpoint |
| HttpClientFactory + IConfiguration + ILogger | Built into ASP.NET Core 9 | AI provider client, configuration binding and structured logging |
| Custom middleware | Application code | Exception handling, concurrency conflict handling and audit save-changes interceptor |

### Testing and development tools

| Tool | Version | Used for |
|---|---|---|
| xUnit | 2.9.3 | Backend test framework (`SimpleERP.Tests`) |
| xunit.runner.visualstudio | 2.8.2 | Test discovery/execution for `dotnet test` |
| Microsoft.NET.Test.Sdk | 17.11.2 | .NET test host |
| Microsoft.EntityFrameworkCore.InMemory | 9.0.23 | In-memory EF Core database for order, snapshot, role and AI tests |
| Microsoft.AspNetCore.App FrameworkReference | .NET 9 | Test access to ASP.NET Core SignalR/Identity types |
| Jasmine | ~5.1.0 | Angular unit-test assertions and spies |
| Karma | ~6.4.0 | Angular test runner with ChromeHeadless browser |
| dotnet SDK + `dotnet-ef` | .NET 9+ | Build, test and EF Core migration commands |
| Git + GitHub | — | Source control and collaboration |

## Role permissions

| Area | Admin | Manager | Employee |
|---|---|---|---|
| Dashboard, KPI cards and charts | Yes | Yes | Yes (Recent Transactions hidden) |
| POS checkout (create sales) | Yes | Yes | Yes |
| Inventory / Products | Yes | Yes | No |
| Orders list and order details | Yes | Yes | No |
| Customers and Suppliers | Yes | Yes | No |
| Sales-by-date Reports API | Yes | Yes | No |
| Team Management / users and roles | Yes | No | No |
| Activity Trail / activity logs | Yes | No | No |
| Company Settings | Yes | No | No |
| AI assistant | Full role-scoped snapshot | Operations snapshot (no admin data) | Catalog/stock/help only |
| AI diagnostics endpoint | Yes | No | No |

## Real-time order flow

1. A sale is submitted from POS to `POST /api/Orders` (allowed for Admin, Manager and Employee).
2. `OrderService.CreateOrderAsync` validates items (non-empty, positive quantities, no duplicate products, active products and sufficient stock), recalculates prices on the server, deducts stock, writes `StockAdjustment` rows and commits inside a transaction when the provider is relational.
3. The created order is broadcast through SignalR to the management group only: `OrderHub.ManagementGroup = "orders:management"`, event `NewOrderReceived`.
4. `OrderRealtimeService` on the Angular client builds the connection to `${apiUrl}/hubs/orders` with `@microsoft/signalr` `HubConnectionBuilder`, reads the current JWT in `accessTokenFactory`, enables `withAutomaticReconnect()`, connects only for authenticated Admin/Manager sessions and stops/disposes on logout, 401 deactivation or destroy.
5. The Orders list and Dashboard subscribe to `newOrder$` and refresh their data without a page reload. Employees never open a hub connection.

## AI assistant and grounding

The assistant endpoint is `POST /api/ai/chat` (`[Authorize]`). It builds a role-scoped snapshot from the live database (`ErpSnapshotBuilder`) and follows the same access rules as the API:

- **Admin**: full snapshot including operations, aggregated user/role counts, activity logs and company settings.
- **Manager**: products/stock, orders/revenue, customers, suppliers and reports API capabilities; no users/team data, activity logs or company settings.
- **Employee**: active product catalog, stock counts and how-to guidance only; no orders, revenue, customers, suppliers, users, logs or settings.

Strict grounding rules:

- The `RoleGuide` line in the snapshot is the single source of documented screens, controls and workflow facts; the system prompt forbids describing screens, filters, exports, printing, emailing or steps not listed there.
- The assistant documents that there is **no separate Reports menu screen or report page** — sales-by-date reports exist only through the Reports API.
- How-to/workflow questions in Arabic and English are answered deterministically from the role guide/fallback path, so the LLM cannot invent UI controls.
- Data questions use the configured provider (`Gemini` by default, or OpenAI-compatible endpoints) with the grounded system prompt; when no API key is configured, the provider fails, rate-limits or times out, a rule-based reply is built from the same database snapshot so numbers are never invented.
- The frontend AI chat widget (`app-ai-chat-widget`) calls `/api/ai/chat` and displays fallback notices and suggested follow-up questions.

## Project structure

```text
Simple-Erp-System/
├── Simple ERP (Backend - .NET API)/
│   ├── SimpleERP/
│   │   ├── Controllers/    Auth, Customers, Dashboard, Logs, Orders, Products, Reports, Settings, Suppliers, Users, Ai
│   │   ├── Models/         Entities and enums (Order, OrderItem, Product, StockAdjustment, Customer, Supplier, ActivityLog, AuditLog, CompanySettings, ApplicationUser, ...)
│   │   ├── DTOs/           Request/response contracts (Orders, Products, Reports, Users, Ai, Dashboard, ...)
│   │   ├── Services/       OrderService; Ai/ (ErpSnapshotBuilder, AiAssistantService, HttpAiChatProvider, IAiChatProvider, AiSettings)
│   │   ├── Hubs/           OrderHub (SignalR, `/hubs/orders`, group `orders:management`)
│   │   ├── Middleware/     Exception and concurrency handling; audit save-changes interceptor
│   │   ├── Data/           ApplicationDbContext
│   │   ├── Migrations/     EF Core migrations
│   │   ├── Program.cs      DI, Identity, JWT, CORS, SignalR, Swagger, health checks, pipeline
│   │   └── DbInitializer.cs  Seeds roles, optional demo accounts and opt-in demo catalogue
│   └── SimpleERP.Tests/    xUnit tests: OrderServiceTests, RoleAccessTests, AiAssistantServiceTests, TestInfrastructure
├── Simple ERP (Frontend-Angular)/
│   ├── src/app/core/       API client (erp.api.ts), guards, interceptors, services (Auth, OrderRealtime, AiChat, Product, Settings, Loading, ...)
│   ├── src/app/features/   admin, auth, crm, dashboard, landing, logs, orders, pos, products, settings, srm
│   ├── src/app/layout/     Main layout and AI chat widget
│   ├── src/environments/   API URL configuration
│   ├── src/assets/         Static assets and screenshots
│   ├── angular.json        Build and Karma test configuration
│   └── package.json        Frontend dependencies and scripts
├── screenshots/            README screenshots
├── .github/                Repository automation
├── .gitignore
└── README.md
```

## Getting started

Requirements: .NET 9 SDK, Node.js 20+ with npm, SQL Server (LocalDB works), and the `dotnet-ef` tool.

### Backend

```bash
cd "Simple ERP (Backend - .NET API)/SimpleERP"
# set ConnectionStrings:DefaultConnection and the JWT settings (see Configuration)
dotnet restore
dotnet ef database update
dotnet run
```

The API listens on `http://localhost:5245` (and `https://localhost:7101`). Swagger is at `/swagger`, the SignalR hub is at `/hubs/orders`, and the health endpoint is `/health`.

### Frontend

```bash
cd "Simple ERP (Frontend-Angular)"
npm install
npm start
```

Open `http://localhost:4200`. The API address is `apiUrl` in `src/environments/environment.ts`. It currently points at a hosted test API, so change it to `http://localhost:5245` to use your local backend. The API's CORS policy allows `http://localhost:4200`.

## Testing

### Backend tests (xUnit + EF Core InMemory)

```bash
cd "Simple ERP (Backend - .NET API)/SimpleERP"
dotnet test ../SimpleERP.Tests/SimpleERP.Tests.csproj
```

Covered areas:

- **Order creation and stock**: server-side pricing, stock deduction, `StockAdjustment` rows, transaction/rollback behavior and SignalR management-group broadcast.
- **Validation**: empty items, zero/negative quantities, duplicate products, missing products, inactive products and insufficient stock (including no partial stock persistence).
- **Role access**: authorization attributes for order read/write, reports and AI diagnostics endpoints; Admin/Manager/Employee snapshot boundaries and strict `RoleGuide` content.
- **AI assistant**: strict grounding for English/Arabic how-to questions, deterministic fallback, no provider call for workflow questions, provider prompt contents, rate-limit fallback and role boundaries.

### Frontend tests (Jasmine + Karma + ChromeHeadless)

```bash
cd "Simple ERP (Frontend-Angular)"
npx ng test --watch=false --browsers=ChromeHeadless
```

Covered areas:

- `deactivationInterceptor`: 401 from protected API logs out and redirects to `/login`; 403 preserves the session; 401 from an auth request preserves an existing session.
- `AiChatService`: posts `message` and only the latest 8 history turns to `/api/ai/chat`.
- `OrderRealtimeService`: connects only for authenticated Admin/Manager, ignores Employee/unauthenticated sessions, reads the current JWT on every connection attempt, forwards `NewOrderReceived` to `newOrder$`, stops on logout/destroy and configures `/hubs/orders` with automatic reconnect.

### Production build and type check

```bash
cd "Simple ERP (Frontend-Angular)"
npx tsc -p tsconfig.app.json --noEmit
npx ng build --configuration production
```

## Configuration

The backend reads its settings from `appsettings.json` or environment variables. Do not commit real connection strings, JWT secrets or AI API keys.

| Setting | Environment variable examples | Purpose |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | `ConnectionStrings__DefaultConnection` | SQL Server connection string |
| `Jwt:Secret` (or legacy `Jwt:Key`) | `Jwt__Secret` | JWT signing key |
| `Jwt:Issuer` / `Jwt:Audience` | `Jwt__Issuer`, `Jwt__Audience` | JWT validation issuer and audience |
| `Seed:Enable` | `Seed__Enable` | Enables demo account seeding in non-development environments |
| `Seed:DemoData` | `Seed__DemoData` | Also seeds the sample categories, suppliers, customers, products and historical orders (requires `Seed:Enable`) |
| `Database:ApplyMigrations` | `Database__ApplyMigrations` | Runs migrations at startup when enabled |
| `Swagger:Enable` | `Swagger__Enable` | Exposes Swagger outside Development |
| `Cors:AllowedOrigins` | `Cors__AllowedOrigins__0` | Allowed Angular origins |
| `Ai:Provider` | `Ai__Provider` | `Gemini` (default) or an OpenAI-compatible provider |
| `Ai:BaseUrl` | `Ai__BaseUrl` | Optional provider API base URL override |
| `Ai:Model` | `Ai__Model` | Chat model name (for example `gemini-2.5-flash`) |
| `Ai:ApiKey` | `Ai__ApiKey` | Provider API key; when empty the deterministic local fallback answers |
| `Ai:TimeoutSeconds` | `Ai__TimeoutSeconds` | HTTP client timeout for provider calls |
| `Ai:MaxTokens` | `Ai__MaxTokens` | Completion token limit |

On first start `DbInitializer` creates the three roles and, when seeding is enabled, the demo accounts. Change seeded passwords right after your first login and do not expose a public instance with default credentials.

Demo catalogue data is opt-in and idempotent: set `Seed__Enable=true` together with `Seed__DemoData=true` to add sample categories, suppliers, customers, products and a week of historical orders. Each record is matched on a stable key (category name, supplier/customer email, product SKU, order marker), so repeated startups never duplicate or overwrite existing rows. Leave `Seed__DemoData` off in production.

## License

No license file is included in this repository yet.

## Author

Mahmoud El Safi
