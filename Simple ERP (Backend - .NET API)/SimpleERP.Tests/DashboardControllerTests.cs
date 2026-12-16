using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SimpleERP.Controllers;
using SimpleERP.Models;
using Xunit;

namespace SimpleERP.Tests;

public class DashboardControllerTests
{
    private static DashboardController BuildController(
        SimpleERP.Data.ApplicationDbContext db,
        params string[] roles)
    {
        var identity = new ClaimsIdentity(
            roles.Select(role => new Claim(ClaimTypes.Role, role))
                .Append(new Claim(ClaimTypes.NameIdentifier, "1")),
            "TestAuth");

        return new DashboardController(db)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
            }
        };
    }

    private static async Task SeedInventoryAndOrdersAsync(SimpleERP.Data.ApplicationDbContext db)
    {
        // HasData seeds the two demo products in OnModelCreating; clear them so the
        // assertions describe only the fixtures created here.
        db.Products.RemoveRange(db.Products);
        db.Orders.RemoveRange(db.Orders);
        await db.SaveChangesAsync();

        var category = new Category { Name = "General" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        db.Products.AddRange(
            new Product { Name = "Active A", SKU = "A-1", Price = 10m, StockQuantity = 5, LowStockThreshold = 2, CategoryId = category.Id, IsActive = true },
            new Product { Name = "Active B", SKU = "B-1", Price = 20m, StockQuantity = 0, LowStockThreshold = 3, CategoryId = category.Id, IsActive = true },
            new Product { Name = "Archived", SKU = "C-1", Price = 100m, StockQuantity = 50, LowStockThreshold = 5, CategoryId = category.Id, IsActive = false });

        db.Orders.AddRange(
            new Order { CustomerName = "Today", TotalAmount = 30m, OrderDate = DateTime.UtcNow, Status = OrderStatus.Pending, PaymentMethod = PaymentMethod.Cash, UserId = 1 },
            new Order { CustomerName = "Old", TotalAmount = 70m, OrderDate = DateTime.UtcNow.AddDays(-10), Status = OrderStatus.Delivered, PaymentMethod = PaymentMethod.Cash, UserId = 1 });

        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task GetStats_Admin_ReturnsActiveInventoryAndOrderMetrics()
    {
        using var db = TestDb.CreateContext();
        await SeedInventoryAndOrdersAsync(db);

        var controller = BuildController(db, "Admin");
        var result = await controller.GetStats();

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var stats = Assert.IsType<SimpleERP.DTOs.DashboardStatsDto>(ok.Value);

        // Active-only inventory: archived product (50 units, $100) is excluded.
        Assert.Equal(2, stats.TotalProducts);
        Assert.Equal(50m, stats.TotalStockValue); // 10*5 + 20*0
        Assert.Equal(1, stats.OutOfStockCount);   // only 0 <= 3; 5 > 2
        Assert.NotNull(stats.TodaySales);
        Assert.Equal(30m, stats.TodaySales);
        Assert.Equal(1, stats.RecentOrdersCount);
        Assert.NotNull(stats.SalesTrends);
        Assert.NotEmpty(stats.SalesTrends!);
    }

    [Fact]
    public async Task GetStats_Employee_OmitsRevenueAndOrderMetrics()
    {
        using var db = TestDb.CreateContext();
        await SeedInventoryAndOrdersAsync(db);

        var controller = BuildController(db, "Employee");
        var result = await controller.GetStats();

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var stats = Assert.IsType<SimpleERP.DTOs.DashboardStatsDto>(ok.Value);

        Assert.Equal(2, stats.TotalProducts);
        Assert.Equal(50m, stats.TotalStockValue);
        Assert.Null(stats.TodaySales);
        Assert.Null(stats.RecentOrdersCount);
        Assert.Null(stats.SalesTrends);

        // The serializer must not emit the sensitive fields for Employee at all.
        var json = System.Text.Json.JsonSerializer.Serialize(stats);
        Assert.DoesNotContain("todaySales", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("recentOrdersCount", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("salesTrends", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProductsStats_ReturnsRealActiveAggregates_NotMockValues()
    {
        using var db = TestDb.CreateContext();
        await SeedInventoryAndOrdersAsync(db);

        var controller = new ProductsController(db);
        var result = await controller.GetStats();

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var stats = Assert.IsType<SimpleERP.DTOs.DashboardStatsDto>(ok.Value);

        Assert.Equal(2, stats.TotalProducts);
        Assert.Equal(50m, stats.TotalStockValue);
        Assert.Equal(1, stats.OutOfStockCount);
        Assert.NotEqual(50, stats.TotalProducts);
        Assert.NotEqual(12500.50m, stats.TotalStockValue);
    }
}
