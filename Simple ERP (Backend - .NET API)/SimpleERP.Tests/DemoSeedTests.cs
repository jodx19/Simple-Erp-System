using Microsoft.EntityFrameworkCore;
using SimpleERP;
using Xunit;

namespace SimpleERP.Tests;

public class DemoSeedTests
{
    private static async Task<(int Products, int Suppliers, int Customers, int Orders)> CountDemoDataAsync(
        SimpleERP.Data.ApplicationDbContext db) =>
        (
            await db.Products.CountAsync(p => p.SKU.StartsWith("DEMO-")),
            await db.Suppliers.CountAsync(s => s.Email!.StartsWith("suppliers.")),
            await db.Customers.CountAsync(c => c.Email!.StartsWith("customers.")),
            await db.Orders.CountAsync()
        );

    [Fact]
    public async Task SeedDemoData_CreatesCatalogueAndHistory()
    {
        using var db = TestDb.CreateContext();

        await DbInitializer.SeedDemoDataAsync(db);

        var counts = await CountDemoDataAsync(db);
        Assert.Equal(7, counts.Products);
        Assert.Equal(3, counts.Suppliers);
        Assert.Equal(5, counts.Customers);
        Assert.Equal(10, counts.Orders);

        // Every seeded order must have items and a non-zero total so dashboards are real.
        var orders = await db.Orders.Include(o => o.Items).ToListAsync();
        Assert.All(orders, order =>
        {
            Assert.NotNull(order.Items);
            Assert.NotEmpty(order.Items!);
            Assert.True(order.TotalAmount > 0);
        });
    }

    [Fact]
    public async Task SeedDemoData_IsIdempotent_WhenRunTwice()
    {
        using var db = TestDb.CreateContext();

        await DbInitializer.SeedDemoDataAsync(db);
        var first = await CountDemoDataAsync(db);

        // A second startup (or a restarted container) must not duplicate anything.
        await DbInitializer.SeedDemoDataAsync(db);
        var second = await CountDemoDataAsync(db);

        Assert.Equal(first, second);
        Assert.Equal(10, second.Orders);
    }
}
