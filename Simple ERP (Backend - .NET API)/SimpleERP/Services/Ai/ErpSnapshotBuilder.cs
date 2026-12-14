using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SimpleERP.Data;

namespace SimpleERP.Services.Ai
{
    public sealed record ProductLine(
        string Name,
        string Sku,
        int StockQuantity,
        int LowStockThreshold,
        decimal Price,
        bool IsActive)
    {
        public string Status => StockQuantity <= 0
            ? "out of stock"
            : StockQuantity <= LowStockThreshold ? "low stock" : "in stock";
    }

    /// <summary>
    /// Read-only snapshot of the ERP data the assistant is allowed to see for a role.
    /// Employees only receive catalog/stock facts; Admin/Manager also receive order,
    /// revenue and operational totals. Everything here comes from the database.
    /// </summary>
    public sealed record ErpSnapshot
    {
        public required string Role { get; init; }
        public bool CanViewOperations { get; init; }
        public IReadOnlyList<ProductLine> Products { get; init; } = Array.Empty<ProductLine>();
        public IReadOnlyList<ProductLine> LowStock { get; init; } = Array.Empty<ProductLine>();
        public int ActiveProductCount { get; init; }
        public decimal InventoryValue { get; init; }
        public int LowStockCount { get; init; }
        public int OutOfStockCount { get; init; }
        public int TodayOrders { get; init; }
        public decimal TodayRevenue { get; init; }
        public int WeekOrders { get; init; }
        public decimal WeekRevenue { get; init; }
        public int PendingOrders { get; init; }
        public int ActiveCustomers { get; init; }
        public int ActiveSuppliers { get; init; }
        public string PromptContext { get; init; } = string.Empty;
    }

    public class ErpSnapshotBuilder
    {
        private const int MaxProductsInPrompt = 30;
        private const int MaxLowStockInPrompt = 10;

        private readonly ApplicationDbContext _db;

        public ErpSnapshotBuilder(ApplicationDbContext db)
        {
            _db = db;
        }

        public async Task<ErpSnapshot> BuildAsync(string role, CancellationToken cancellationToken)
        {
            var canViewOperations = role is "Admin" or "Manager";

            var products = await _db.Products
                .AsNoTracking()
                .Select(p => new ProductLine(p.Name, p.SKU, p.StockQuantity, p.LowStockThreshold, p.Price, p.IsActive))
                .ToListAsync(cancellationToken);

            var activeProducts = products.Where(p => p.IsActive).ToList();
            var lowStock = activeProducts
                .Where(p => p.StockQuantity <= p.LowStockThreshold)
                .OrderBy(p => p.StockQuantity)
                .ThenBy(p => p.Name)
                .ToList();

            int todayOrders = 0, weekOrders = 0, pendingOrders = 0, activeCustomers = 0, activeSuppliers = 0;
            decimal todayRevenue = 0m, weekRevenue = 0m;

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

                pendingOrders = await _db.Orders
                    .CountAsync(o => o.Status == SimpleERP.Models.OrderStatus.Pending, cancellationToken);

                activeCustomers = await _db.Customers.CountAsync(c => c.IsActive, cancellationToken);
                activeSuppliers = await _db.Suppliers.CountAsync(s => s.IsActive, cancellationToken);
            }

            var snapshot = new ErpSnapshot
            {
                Role = role,
                CanViewOperations = canViewOperations,
                Products = activeProducts,
                LowStock = lowStock,
                ActiveProductCount = activeProducts.Count,
                InventoryValue = activeProducts.Sum(p => p.Price * p.StockQuantity),
                LowStockCount = lowStock.Count,
                OutOfStockCount = activeProducts.Count(p => p.StockQuantity <= 0),
                TodayOrders = todayOrders,
                TodayRevenue = todayRevenue,
                WeekOrders = weekOrders,
                WeekRevenue = weekRevenue,
                PendingOrders = pendingOrders,
                ActiveCustomers = activeCustomers,
                ActiveSuppliers = activeSuppliers
            };

            return snapshot with { PromptContext = BuildPromptContext(snapshot, lowStock, activeProducts) };
        }

        private static string BuildPromptContext(
            ErpSnapshot snapshot,
            IReadOnlyList<ProductLine> lowStock,
            IReadOnlyList<ProductLine> activeProducts)
        {
            var builder = new StringBuilder();

            builder.AppendLine($"Current UTC time: {DateTime.UtcNow:yyyy-MM-dd HH:mm}");
            builder.AppendLine($"User role: {snapshot.Role}");
            builder.AppendLine($"Active products: {snapshot.ActiveProductCount}");
            builder.AppendLine($"Inventory value: USD {snapshot.InventoryValue.ToString("0.00", CultureInfo.InvariantCulture)}");
            builder.AppendLine($"Products at or below low-stock threshold: {snapshot.LowStockCount}");
            builder.AppendLine($"Products out of stock: {snapshot.OutOfStockCount}");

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
                    $"USD {product.Price.ToString("0.00", CultureInfo.InvariantCulture)}, status {product.Status}");
            }

            if (snapshot.CanViewOperations)
            {
                builder.AppendLine($"Orders today: {snapshot.TodayOrders}, revenue today: USD {snapshot.TodayRevenue.ToString("0.00", CultureInfo.InvariantCulture)}");
                builder.AppendLine($"Orders in the last 7 days: {snapshot.WeekOrders}, revenue: USD {snapshot.WeekRevenue.ToString("0.00", CultureInfo.InvariantCulture)}");
                builder.AppendLine($"Pending orders: {snapshot.PendingOrders}");
                builder.AppendLine($"Active customers: {snapshot.ActiveCustomers}, active suppliers: {snapshot.ActiveSuppliers}");
            }
            else
            {
                builder.AppendLine("Order, revenue and customer analytics are NOT available for this role.");
            }

            return builder.ToString();
        }
    }
}
