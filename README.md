# Simple ERP System

![.NET 9](https://img.shields.io/badge/.NET-9-512BD4)
![Angular 17](https://img.shields.io/badge/Angular-17-DD0031?logo=angular&logoColor=white)
![SQL Server](https://img.shields.io/badge/SQL_Server-CC2927?logo=microsoftsqlserver&logoColor=white)

A full-stack ERP web application for small businesses, built with **Angular 17** and an **ASP.NET Core 9 Web API**. It covers orders, customers, suppliers, point of sale, inventory, reporting and user management in one dashboard.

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

- **Dashboard** and **reports**: business overview with charts (Chart.js)
- **Orders**: create and manage orders with order items; live order updates through a SignalR hub (`/hubs/orders`)
- **Customers**: customer records
- **Suppliers**: supplier records
- **POS**: point-of-sale screen for selecting products and checking out
- **Products and inventory**: products, categories, stock levels and stock adjustments
- **Activity logs and audit logs**: record of user and system actions
- **Settings**: company settings
- **Users and roles**: user management with three roles (Admin, Manager, Employee), account-disabled handling
- **Authentication**: registration and login with JWT bearer tokens and ASP.NET Core Identity (BCrypt is also referenced)
- **Error handling**: middleware for exceptions and database concurrency conflicts

## Tech stack

| Layer | Technology |
|---|---|
| Frontend | Angular 17, Angular Material and CDK, SCSS, RxJS, Chart.js (ng2-charts), jsPDF, SignalR client, jwt-decode |
| API client | Generated with NSwag (`nswag.json`) |
| Backend | ASP.NET Core 9 Web API, Entity Framework Core 9, ASP.NET Core Identity |
| Database | SQL Server |
| Auth | JWT bearer |
| Real time | SignalR |
| API docs | Swagger (Swashbuckle) |

## Project structure

```text
Simple-Erp-System/
├── Simple ERP (Backend - .NET API)/SimpleERP/
│   ├── Controllers/    Auth, Customers, Dashboard, Logs, Orders, Products, Reports, Settings, Suppliers, Users
│   ├── Models/         Entities (Order, Product, Customer, Supplier, AuditLog, ...)
│   ├── DTOs/
│   ├── Services/       OrderService
│   ├── Hubs/           OrderHub (SignalR)
│   ├── Middleware/     Exception and concurrency handling
│   ├── Migrations/     EF Core migrations
│   └── DbInitializer.cs  Seeds roles and a default admin user
├── Simple ERP (Frontend-Angular)/
│   └── src/app/        core, features, layout
└── screenshots/
```

## Getting started

Requirements: .NET 9 SDK, Node.js, SQL Server (LocalDB works), and the `dotnet-ef` tool.

### Backend

```bash
cd "Simple ERP (Backend - .NET API)/SimpleERP"
# set ConnectionStrings:DefaultConnection and the JWT settings (see Configuration)
dotnet restore
dotnet ef database update
dotnet run
```

The API listens on `http://localhost:5245` (and `https://localhost:7101`). Swagger is at `/swagger`.

### Frontend

```bash
cd "Simple ERP (Frontend-Angular)"
npm install
npm start
```

Open `http://localhost:4200`. The API address is `apiUrl` in `src/environments/environment.ts`. It currently points at a hosted test API, so change it to `http://localhost:5245` to use your local backend. The API's CORS policy allows `http://localhost:4200`.

## Configuration

The backend reads its settings from `appsettings.json` or environment variables: the `DefaultConnection` connection string and the JWT settings. Do not commit real connection strings or keys.

On first start `DbInitializer` creates the three roles and a default admin account (`admin@erp.com`). Change its password right after your first login and do not expose a public instance with the seeded credentials.

## License

No license file is included in this repository yet.

## Author

Mahmoud El Safi
