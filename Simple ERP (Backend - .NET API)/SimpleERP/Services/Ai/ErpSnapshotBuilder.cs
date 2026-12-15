using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SimpleERP.Data;
using SimpleERP.Models;

namespace SimpleERP.Services.Ai
{
    public sealed record ProductLine(
        string Name,
        string Sku,
        int StockQuantity,
        int LowStockThreshold,
        decimal Price,
        bool IsActive,
        string? Category = null)
    {
        public string Status => StockQuantity <= 0
            ? "out of stock"
            : StockQuantity <= LowStockThreshold ? "low stock" : "in stock";
    }

    public sealed record CategoryLine(string Name, int ActiveProductCount, int StockQuantity);

    public sealed record OrderLine(
        int Id,
        string CustomerName,
        DateTime OrderDateUtc,
        decimal TotalAmount,
        string Status,
        int ItemCount);

    public sealed record TopProductLine(string Name, string Sku, int UnitsSold, decimal Revenue);

    public sealed record CustomerLine(string Name, bool IsActive);

    public sealed record SupplierLine(string Name, bool IsActive, string? SupplyCategory);

    public sealed record UserSummary(
        int TotalUsers,
        int ActiveUsers,
        int InactiveUsers,
        int Admins,
        int Managers,
        int Employees);

    public sealed record ActivityLine(DateTime TimestampUtc, string Action, string EntityName);

    /// <summary>
    /// Read-only snapshot of the ERP data the assistant is allowed to see for a role.
    /// Mirrors the API's role rules: Employees only receive catalog/stock facts;
    /// Admin/Manager also receive orders, revenue, customers, suppliers and reports;
    /// only Admin receives the aggregate users/roles summary, activity log and
    /// company settings. Only aggregate counts are exposed for users (never emails,
    /// password hashes, security stamps or tokens). Everything comes from the database.
    /// </summary>
    public sealed record ErpSnapshot
    {
        public required string Role { get; init; }
        public bool CanViewOperations { get; init; }
        public bool CanViewUsers { get; init; }
        public bool CanViewLogs { get; init; }
        public bool CanViewSettings { get; init; }

        // Catalog / inventory (all roles)
        public IReadOnlyList<ProductLine> Products { get; init; } = Array.Empty<ProductLine>();
        public IReadOnlyList<ProductLine> LowStock { get; init; } = Array.Empty<ProductLine>();
        public IReadOnlyList<CategoryLine> Categories { get; init; } = Array.Empty<CategoryLine>();
        public int ActiveProductCount { get; init; }
        public int TotalStockUnits { get; init; }
        public decimal InventoryValue { get; init; }
        public int LowStockCount { get; init; }
        public int OutOfStockCount { get; init; }
        /// <summary>Short, role-filtered summary of what the ERP offers this role and how its workflows fit together.</summary>
        public string RoleGuide { get; init; } = string.Empty;

        // Orders / revenue / customers / suppliers (Admin + Manager)
        public int TodayOrders { get; init; }
        public decimal TodayRevenue { get; init; }
        public int WeekOrders { get; init; }
        public decimal WeekRevenue { get; init; }
        public int PendingOrders { get; init; }
        public int TotalOrders { get; init; }
        public decimal TotalRevenue { get; init; }
        public decimal AverageOrderValue { get; init; }
        public int ProcessingOrders { get; init; }
        public int ShippedOrders { get; init; }
        public int DeliveredOrders { get; init; }
        public int CancelledOrders { get; init; }
        public IReadOnlyList<OrderLine> RecentOrders { get; init; } = Array.Empty<OrderLine>();
        public IReadOnlyList<TopProductLine> TopProducts { get; init; } = Array.Empty<TopProductLine>();
        public int ActiveCustomers { get; init; }
        public int TotalCustomers { get; init; }
        public IReadOnlyList<CustomerLine> Customers { get; init; } = Array.Empty<CustomerLine>();
        public int ActiveSuppliers { get; init; }
        public int TotalSuppliers { get; init; }
        public IReadOnlyList<SupplierLine> Suppliers { get; init; } = Array.Empty<SupplierLine>();

        // Admin only
        public UserSummary? Users { get; init; }
        public int ActivityLogCount { get; init; }
        public IReadOnlyList<ActivityLine> RecentActivity { get; init; } = Array.Empty<ActivityLine>();
        public string? CompanyName { get; init; }
        public string? Currency { get; init; }

        public string PromptContext { get; init; } = string.Empty;
    }

    public class ErpSnapshotBuilder
    {
        private const int MaxProductsInPrompt = 30;
        private const int MaxLowStockInPrompt = 10;
        private const int MaxCategoriesInPrompt = 15;
        private const int MaxCustomersInPrompt = 15;
        private const int MaxSuppliersInPrompt = 10;
        private const int MaxRecentOrdersInPrompt = 5;
        private const int MaxTopProductsInPrompt = 5;
        private const int MaxActivityInPrompt = 5;

        private readonly ApplicationDbContext _db;

        public ErpSnapshotBuilder(ApplicationDbContext db)
        {
            _db = db;
        }

        public async Task<ErpSnapshot> BuildAsync(string role, CancellationToken cancellationToken)
        {
            var isAdmin = string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase);
            var canViewOperations = isAdmin || string.Equals(role, "Manager", StringComparison.OrdinalIgnoreCase);

            var products = await _db.Products
                .AsNoTracking()
                .Select(p => new ProductLine(
                    p.Name,
                    p.SKU,
                    p.StockQuantity,
                    p.LowStockThreshold,
                    p.Price,
                    p.IsActive,
                    p.Category != null ? p.Category.Name : null))
                .ToListAsync(cancellationToken);

            var activeProducts = products.Where(p => p.IsActive).ToList();
            var lowStock = activeProducts
                .Where(p => p.StockQuantity <= p.LowStockThreshold)
                .OrderBy(p => p.StockQuantity)
                .ThenBy(p => p.Name)
                .ToList();

            var categoryNames = await _db.Categories
                .AsNoTracking()
                .Select(c => c.Name)
                .ToListAsync(cancellationToken);

            var categories = categoryNames
                .Select(name =>
                {
                    var items = activeProducts
                        .Where(p => string.Equals(p.Category, name, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    return new CategoryLine(name, items.Count, items.Sum(p => p.StockQuantity));
                })
                .OrderBy(c => c.Name)
                .ToList();

            int todayOrders = 0, weekOrders = 0, pendingOrders = 0, totalOrders = 0;
            int processingOrders = 0, shippedOrders = 0, deliveredOrders = 0, cancelledOrders = 0;
            int activeCustomers = 0, totalCustomers = 0, activeSuppliers = 0, totalSuppliers = 0;
            decimal todayRevenue = 0m, weekRevenue = 0m, totalRevenue = 0m, averageOrderValue = 0m;
            List<OrderLine> recentOrders = new();
            List<TopProductLine> topProducts = new();
            List<CustomerLine> customers = new();
            List<SupplierLine> suppliers = new();

            if (canViewOperations)
            {
                var today = DateTime.UtcNow.Date;
                var weekStart = today.AddDays(-6);

                todayOrders = await _db.Orders.CountAsync(o => o.OrderDate >= today, cancellationToken);
                todayRevenue = await _db.Orders
                    .Where(o => o.OrderDate >= today)
                    .SumAsync(o => (decimal?)o.TotalAmount, cancellationToken) ?? 0m;

                weekOrders = await _db.Orders.CountAsync(o => o.OrderDate >= weekStart, cancellationToken);
                weekRevenue = await _db.Orders
                    .Where(o => o.OrderDate >= weekStart)
                    .SumAsync(o => (decimal?)o.TotalAmount, cancellationToken) ?? 0m;

                totalOrders = await _db.Orders.CountAsync(cancellationToken);
                totalRevenue = await _db.Orders
                    .SumAsync(o => (decimal?)o.TotalAmount, cancellationToken) ?? 0m;
                averageOrderValue = totalOrders > 0 ? totalRevenue / totalOrders : 0m;

                var statusCounts = await _db.Orders
                    .AsNoTracking()
                    .GroupBy(o => o.Status)
                    .Select(g => new { Status = g.Key, Count = g.Count() })
                    .ToListAsync(cancellationToken);

                int CountStatus(OrderStatus status) =>
                    statusCounts.FirstOrDefault(s => s.Status == status)?.Count ?? 0;

                pendingOrders = CountStatus(OrderStatus.Pending);
                processingOrders = CountStatus(OrderStatus.Processing);
                shippedOrders = CountStatus(OrderStatus.Shipped);
                deliveredOrders = CountStatus(OrderStatus.Delivered);
                cancelledOrders = CountStatus(OrderStatus.Cancelled);

                var recentOrderRows = await _db.Orders
                    .AsNoTracking()
                    .OrderByDescending(o => o.OrderDate)
                    .Take(MaxRecentOrdersInPrompt)
                    .Select(o => new
                    {
                        o.Id,
                        o.CustomerName,
                        CustomerDbName = o.Customer != null ? o.Customer.Name : null,
                        o.OrderDate,
                        o.TotalAmount,
                        o.Status,
                        ItemCount = o.Items != null ? o.Items.Count : 0
                    })
                    .ToListAsync(cancellationToken);

                recentOrders = recentOrderRows
                    .Select(o => new OrderLine(
                        o.Id,
                        !string.IsNullOrWhiteSpace(o.CustomerName)
                            ? o.CustomerName
                            : !string.IsNullOrWhiteSpace(o.CustomerDbName) ? o.CustomerDbName! : "Guest",
                        o.OrderDate,
                        o.TotalAmount,
                        o.Status.ToString(),
                        o.ItemCount))
                    .ToList();

                var topRows = await _db.OrderItems
                    .AsNoTracking()
                    .Where(oi => oi.Order != null && oi.Order.Status != OrderStatus.Cancelled && oi.Product != null)
                    .GroupBy(oi => new { oi.Product!.Name, oi.Product!.SKU })
                    .Select(g => new
                    {
                        g.Key.Name,
                        g.Key.SKU,
                        Units = g.Sum(x => x.Quantity),
                        Revenue = g.Sum(x => x.Quantity * x.UnitPrice)
                    })
                    .OrderByDescending(x => x.Units)
                    .Take(MaxTopProductsInPrompt)
                    .ToListAsync(cancellationToken);

                topProducts = topRows
                    .Select(t => new TopProductLine(t.Name, t.SKU, t.Units, t.Revenue))
                    .ToList();

                var customerRows = await _db.Customers
                    .AsNoTracking()
                    .OrderBy(c => c.Name)
                    .Select(c => new { c.Name, c.IsActive })
                    .ToListAsync(cancellationToken);

                customers = customerRows.Select(c => new CustomerLine(c.Name, c.IsActive)).ToList();
                totalCustomers = customers.Count;
                activeCustomers = customers.Count(c => c.IsActive);

                var supplierRows = await _db.Suppliers
                    .AsNoTracking()
                    .OrderBy(s => s.Name)
                    .Select(s => new { s.Name, s.IsActive, s.SupplyCategory })
                    .ToListAsync(cancellationToken);

                suppliers = supplierRows
                    .Select(s => new SupplierLine(s.Name, s.IsActive, s.SupplyCategory))
                    .ToList();
                totalSuppliers = suppliers.Count;
                activeSuppliers = suppliers.Count(s => s.IsActive);
            }

            UserSummary? users = null;
            int activityLogCount = 0;
            List<ActivityLine> recentActivity = new();
            string? companyName = null;
            string? currency = null;

            if (isAdmin)
            {
                var totalUsers = await _db.Users.CountAsync(cancellationToken);
                var activeUsers = await _db.Users.CountAsync(u => u.IsActive, cancellationToken);

                var roleCounts = await (
                    from userRole in _db.UserRoles.AsNoTracking()
                    join roleRow in _db.Roles.AsNoTracking() on userRole.RoleId equals roleRow.Id
                    group userRole by roleRow.Name into g
                    select new { RoleName = g.Key, Count = g.Count() }
                ).ToListAsync(cancellationToken);

                int RoleCount(string name) =>
                    roleCounts.FirstOrDefault(r =>
                        string.Equals(r.RoleName, name, StringComparison.OrdinalIgnoreCase))?.Count ?? 0;

                users = new UserSummary(
                    totalUsers,
                    activeUsers,
                    Math.Max(0, totalUsers - activeUsers),
                    RoleCount("Admin"),
                    RoleCount("Manager"),
                    RoleCount("Employee"));

                activityLogCount = await _db.ActivityLogs.CountAsync(cancellationToken);

                var activityRows = await _db.ActivityLogs
                    .AsNoTracking()
                    .OrderByDescending(l => l.Timestamp)
                    .Take(MaxActivityInPrompt)
                    .Select(l => new { l.Timestamp, l.Action, l.EntityName })
                    .ToListAsync(cancellationToken);

                recentActivity = activityRows
                    .Select(a => new ActivityLine(a.Timestamp, a.Action, a.EntityName))
                    .ToList();

                var settings = await _db.CompanySettings
                    .AsNoTracking()
                    .FirstOrDefaultAsync(cancellationToken);

                companyName = settings?.CompanyName;
                currency = settings?.Currency;
            }

            var snapshot = new ErpSnapshot
            {
                Role = role,
                CanViewOperations = canViewOperations,
                CanViewUsers = isAdmin,
                CanViewLogs = isAdmin,
                CanViewSettings = isAdmin,
                Products = activeProducts,
                LowStock = lowStock,
                Categories = categories,
                ActiveProductCount = activeProducts.Count,
                TotalStockUnits = activeProducts.Sum(p => p.StockQuantity),
                InventoryValue = activeProducts.Sum(p => p.Price * p.StockQuantity),
                LowStockCount = lowStock.Count,
                OutOfStockCount = activeProducts.Count(p => p.StockQuantity <= 0),
                TodayOrders = todayOrders,
                TodayRevenue = todayRevenue,
                WeekOrders = weekOrders,
                WeekRevenue = weekRevenue,
                PendingOrders = pendingOrders,
                TotalOrders = totalOrders,
                TotalRevenue = totalRevenue,
                AverageOrderValue = averageOrderValue,
                ProcessingOrders = processingOrders,
                ShippedOrders = shippedOrders,
                DeliveredOrders = deliveredOrders,
                CancelledOrders = cancelledOrders,
                RecentOrders = recentOrders,
                TopProducts = topProducts,
                ActiveCustomers = activeCustomers,
                TotalCustomers = totalCustomers,
                Customers = customers,
                ActiveSuppliers = activeSuppliers,
                TotalSuppliers = totalSuppliers,
                Suppliers = suppliers,
                Users = users,
                ActivityLogCount = activityLogCount,
                RecentActivity = recentActivity,
                CompanyName = companyName,
                Currency = currency,
                RoleGuide = BuildRoleGuide(role)
            };

            return snapshot with { PromptContext = BuildPromptContext(snapshot, activeProducts, lowStock) };
        }

        private static string AccessSummary(string role) => role switch
        {
            "Admin" =>
                "Admin can view all ERP data: products/stock, orders and revenue, customers, suppliers, sales-by-date reports (Reports API only), users/roles summary, activity log and company settings.",
            "Manager" =>
                "Manager can view products/stock, orders and revenue, customers, suppliers and sales-by-date reports (Reports API only). Manager CANNOT view users/team data, activity logs or company settings.",
            _ =>
                "Employee can only view product catalog, stock levels and how-to guidance (including POS checkout). Employee CANNOT view order lists, revenue, reports, customer/supplier data, users/team data, activity logs or company settings."
        };

        // Strict grounding rule: this guide is the ONLY source of UI/workflow facts.
        // Anything not listed here (extra filters, exports, emailing, receipts, report
        // screens, etc.) must not be described by the assistant.
        internal static string BuildRoleGuide(string role)
        {
            const string dashboard =
                "Dashboard (KPI cards Today's Revenue, Stock Valuation, Daily Orders and Stock Alerts; " +
                "Revenue Performance 7-day bar chart; Inventory Flow chart; Refresh Dashboard button; " +
                "Recent Transactions table with a View All Transactions link to Orders)";
            const string pos =
                "POS (Search Items box by Name or SKU that also accepts barcode scans; click a product card to add it to the cart; " +
                "adjust cart quantity with the - and + buttons; Clear Basket button; Payment Method select with Cash, Credit Card, " +
                "Bank Transfer and Other; optional Order Notes; Complete Purchase button; the server validates stock, " +
                "recalculates prices, deducts stock and records the order)";
            const string inventory =
                "Inventory (products list with search, Category, Status and Stock filters; New Product button; per-row menu with " +
                "Edit Details, Hide Product/Show Product and Delete Permanently; the Adjust Stock, Transfer Stock and Restock menu " +
                "items are placeholders only and do not change stock)";
            const string orders =
                "Orders (order list; Search Customer or ID field; Status, Payment and Date Range select filters; clicking a row opens " +
                "the Order Details drawer; the Edit Order, Cancel Order and Download Invoice buttons are placeholders only)";
            const string teamManagement =
                "Team Management (Admin only: user search, Role and Status filters; row menu with View Full Profile, " +
                "Suspend Access/Restore Access and Modify Authority with Make Admin/Make Manager/Make Employee; " +
                "the Invite User button is a placeholder only)";
            const string reportsNote =
                "There is no Reports menu screen, report page, report date picker or report filters: sales-by-date reports exist only " +
                "as the Reports API and are restricted to Admin/Manager.";

            return role switch
            {
                "Admin" =>
                    $"Documented screens and controls (the ONLY UI facts you may describe): {dashboard}; {pos}; {inventory}; {orders}; " +
                    $"Customers (CRM) and Suppliers (SRM) list screens; {teamManagement}; " +
                    "Activity Trail (recorded activity log entries); Settings (company settings form). " +
                    $"{reportsNote} Never describe controls, filters, steps, exports, printing, emailing or screens not explicitly listed here.",
                "Manager" =>
                    $"Documented screens and controls (the ONLY UI facts you may describe): {dashboard}; {pos}; {inventory}; {orders}; " +
                    "Customers (CRM) and Suppliers (SRM) list screens. Team Management, Activity Trail and Settings are Admin-only. " +
                    $"{reportsNote} Never describe controls, filters, steps, exports, printing, emailing or screens not explicitly listed here.",
                _ =>
                    $"Documented screens and controls (the ONLY UI facts you may describe): {dashboard} but the Recent Transactions table " +
                    $"and View All Transactions link are hidden for Employee accounts; {pos}. Employees cannot open Inventory, Orders, " +
                    "Customers, Suppliers, Team Management, Activity Trail or Settings, and cannot view the product catalog outside POS. " +
                    $"{reportsNote} Never describe controls, filters, steps, exports, printing, emailing or screens not explicitly listed here."
            };
        }

        private static string BuildPromptContext(
            ErpSnapshot snapshot,
            IReadOnlyList<ProductLine> activeProducts,
            IReadOnlyList<ProductLine> lowStock)
        {
            var builder = new StringBuilder();
            var inv = CultureInfo.InvariantCulture;

            builder.AppendLine($"Current UTC time: {DateTime.UtcNow:yyyy-MM-dd HH:mm}");
            builder.AppendLine($"User role: {snapshot.Role}");
            builder.AppendLine($"Role access: {AccessSummary(snapshot.Role)}");
            builder.AppendLine($"Role guide (ONLY documented UI/workflow facts): {snapshot.RoleGuide}");
            builder.AppendLine($"Active products (distinct): {snapshot.ActiveProductCount}");
            builder.AppendLine($"Total stock units (sum of quantities across active products): {snapshot.TotalStockUnits}");
            builder.AppendLine($"Inventory value: USD {snapshot.InventoryValue.ToString("0.00", inv)}");
            builder.AppendLine($"Products at or below low-stock threshold: {snapshot.LowStockCount}");
            builder.AppendLine($"Products out of stock: {snapshot.OutOfStockCount}");

            if (snapshot.Categories.Count > 0)
            {
                builder.AppendLine("Categories:");
                foreach (var category in snapshot.Categories.Take(MaxCategoriesInPrompt))
                {
                    builder.AppendLine(
                        $"- {category.Name}: {category.ActiveProductCount} active products, {category.StockQuantity} units in stock");
                }
            }

            if (lowStock.Count > 0)
            {
                builder.AppendLine("Low/out of stock products:");
                foreach (var product in lowStock.Take(MaxLowStockInPrompt))
                {
                    builder.AppendLine(
                        $"- {product.Name} (SKU {product.Sku}): {product.StockQuantity} in stock, threshold {product.LowStockThreshold}, status {product.Status}");
                }
            }

            builder.AppendLine("Product catalog:");
            foreach (var product in activeProducts.Take(MaxProductsInPrompt))
            {
                builder.AppendLine(
                    $"- {product.Name} (SKU {product.Sku}): {product.StockQuantity} in stock, " +
                    $"USD {product.Price.ToString("0.00", inv)}, status {product.Status}" +
                    (string.IsNullOrWhiteSpace(product.Category) ? string.Empty : $", category {product.Category}"));
            }

            if (snapshot.CanViewOperations)
            {
                builder.AppendLine($"Orders today: {snapshot.TodayOrders}, revenue today: USD {snapshot.TodayRevenue.ToString("0.00", inv)}");
                builder.AppendLine($"Orders in the last 7 days: {snapshot.WeekOrders}, revenue: USD {snapshot.WeekRevenue.ToString("0.00", inv)}");
                builder.AppendLine($"All-time orders: {snapshot.TotalOrders}, total revenue: USD {snapshot.TotalRevenue.ToString("0.00", inv)}, average order value: USD {snapshot.AverageOrderValue.ToString("0.00", inv)}");
                builder.AppendLine(
                    $"Order status counts: Pending {snapshot.PendingOrders}, Processing {snapshot.ProcessingOrders}, " +
                    $"Shipped {snapshot.ShippedOrders}, Delivered {snapshot.DeliveredOrders}, Cancelled {snapshot.CancelledOrders}");

                if (snapshot.RecentOrders.Count > 0)
                {
                    builder.AppendLine("Recent orders:");
                    foreach (var order in snapshot.RecentOrders)
                    {
                        builder.AppendLine(
                            $"- #{order.Id}: {order.CustomerName}, {order.OrderDateUtc:yyyy-MM-dd HH:mm} UTC, " +
                            $"USD {order.TotalAmount.ToString("0.00", inv)}, {order.Status}, {order.ItemCount} item(s)");
                    }
                }
                else
                {
                    builder.AppendLine("Recent orders: none recorded yet.");
                }

                if (snapshot.TopProducts.Count > 0)
                {
                    builder.AppendLine("Best-selling products (excluding cancelled orders):");
                    foreach (var product in snapshot.TopProducts)
                    {
                        builder.AppendLine(
                            $"- {product.Name} (SKU {product.Sku}): {product.UnitsSold} units sold, " +
                            $"USD {product.Revenue.ToString("0.00", inv)} revenue");
                    }
                }
                else
                {
                    builder.AppendLine("Best-selling products (excluding cancelled orders): none recorded yet (no sales in the database).");
                }

                builder.AppendLine($"Customers: {snapshot.TotalCustomers} total, {snapshot.ActiveCustomers} active");
                if (snapshot.Customers.Count > 0)
                {
                    foreach (var customer in snapshot.Customers.Take(MaxCustomersInPrompt))
                        builder.AppendLine($"- {customer.Name} ({(customer.IsActive ? "active" : "inactive")})");
                }

                builder.AppendLine($"Suppliers: {snapshot.TotalSuppliers} total, {snapshot.ActiveSuppliers} active");
                if (snapshot.Suppliers.Count > 0)
                {
                    foreach (var supplier in snapshot.Suppliers.Take(MaxSuppliersInPrompt))
                    {
                        builder.AppendLine(
                            $"- {supplier.Name} ({(supplier.IsActive ? "active" : "inactive")}" +
                            (string.IsNullOrWhiteSpace(supplier.SupplyCategory) ? ")" : $", {supplier.SupplyCategory})"));
                    }
                }
            }
            else
            {
                builder.AppendLine("Order, revenue, report, customer and supplier data are NOT available for this role.");
            }

            if (snapshot.CanViewUsers && snapshot.Users is not null)
            {
                var u = snapshot.Users;
                builder.AppendLine(
                    $"Users summary (Admin only, aggregate counts — no personal data): total {u.TotalUsers}, " +
                    $"active {u.ActiveUsers}, inactive {u.InactiveUsers}; " +
                    $"roles: Admin {u.Admins}, Manager {u.Managers}, Employee {u.Employees}");
            }
            else
            {
                builder.AppendLine("Users/team data is NOT available for this role (Admin only).");
            }

            if (snapshot.CanViewLogs)
            {
                builder.AppendLine($"Activity log (Admin only): {snapshot.ActivityLogCount} recorded actions");
                foreach (var entry in snapshot.RecentActivity.Take(MaxActivityInPrompt))
                {
                    builder.AppendLine(
                        $"- {entry.TimestampUtc:yyyy-MM-dd HH:mm} UTC: {entry.Action} ({entry.EntityName})");
                }
            }
            else
            {
                builder.AppendLine("Activity log and audit data are NOT available for this role (Admin only).");
            }

            if (snapshot.CanViewSettings)
            {
                builder.AppendLine(
                    $"Company settings (Admin only): company name {snapshot.CompanyName ?? "not set"}, " +
                    $"currency {snapshot.Currency ?? "USD"}");
            }
            else
            {
                builder.AppendLine("Company settings are NOT available for this role (Admin only).");
            }

            return builder.ToString();
        }
    }
}
