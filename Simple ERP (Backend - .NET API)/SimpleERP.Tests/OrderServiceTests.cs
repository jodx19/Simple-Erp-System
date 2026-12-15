using Microsoft.EntityFrameworkCore;
using SimpleERP.Data;
using SimpleERP.Hubs;
using SimpleERP.Models;
using SimpleERP.Services;
using Xunit;

namespace SimpleERP.Tests;

public class OrderServiceTests
{
    private static async Task<Order> CreateValidOrderAsync(OrderService service)
    {
        var order = new Order
        {
            CustomerName = "Walk-in Customer",
            PaymentMethod = PaymentMethod.Cash,
            UserId = 1
        };

        var items = new[]
        {
            // A client-supplied price must never be trusted.
            new OrderItem { ProductId = 1, Quantity = 2, UnitPrice = 0.01m },
            new OrderItem { ProductId = 2, Quantity = 3, UnitPrice = 0.01m }
        };

        return await service.CreateOrderAsync(order, items);
    }

    private static async Task AssertNoOrderOrStockSideEffectsAsync(
        ApplicationDbContext db,
        FakeHubContext hub,
        int expectedLaptopStock = 10,
        int expectedMouseStock = 50)
    {
        db.ChangeTracker.Clear();

        Assert.False(await db.Set<Order>().AnyAsync());
        Assert.False(await db.Set<StockAdjustment>().AnyAsync());
        Assert.Equal(expectedLaptopStock, (await db.Set<Product>().SingleAsync(p => p.Id == 1)).StockQuantity);
        Assert.Equal(expectedMouseStock, (await db.Set<Product>().SingleAsync(p => p.Id == 2)).StockQuantity);
        Assert.Equal(0, hub.ManagementProxy.CallCount);
    }

    [Fact]
    public async Task CreateOrderAsync_ValidOrder_DeductsStock_RecordsAdjustments_AndNotifiesManagementGroup()
    {
        using var db = TestDb.CreateContext();
        var hub = new FakeHubContext();
        var service = new OrderService(db, hub);

        var order = await CreateValidOrderAsync(service);

        Assert.True(order.Id > 0);
        Assert.Equal(2 * 1200m + 3 * 25m, order.TotalAmount);
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.NotNull(order.Items);
        Assert.Equal(2, order.Items!.Count);
        Assert.Contains(order.Items, i => i.ProductId == 1 && i.Quantity == 2 && i.UnitPrice == 1200m);
        Assert.Contains(order.Items, i => i.ProductId == 2 && i.Quantity == 3 && i.UnitPrice == 25m);

        db.ChangeTracker.Clear();

        var persistedOrder = await db.Set<Order>().Include(o => o.Items).SingleAsync(o => o.Id == order.Id);
        Assert.Equal(order.TotalAmount, persistedOrder.TotalAmount);
        Assert.Equal(2, persistedOrder.Items!.Count);
        Assert.Equal(8, (await db.Set<Product>().SingleAsync(p => p.Id == 1)).StockQuantity);
        Assert.Equal(47, (await db.Set<Product>().SingleAsync(p => p.Id == 2)).StockQuantity);

        var adjustments = await db.Set<StockAdjustment>().OrderBy(a => a.ProductId).ToListAsync();
        Assert.Equal(2, adjustments.Count);
        Assert.All(adjustments, a =>
        {
            Assert.Equal(StockAdjustmentType.Sale, a.AdjustmentType);
            Assert.Equal($"Order {order.Id}", a.Reason);
            Assert.Equal(order.UserId, a.UserId);
        });
        Assert.Equal(-2, adjustments.Single(a => a.ProductId == 1).QuantityChanged);
        Assert.Equal(-3, adjustments.Single(a => a.ProductId == 2).QuantityChanged);

        Assert.Equal(OrderHub.ManagementGroup, hub.LastGroup);
        Assert.Equal("NewOrderReceived", hub.ManagementProxy.Method);
        Assert.Equal(1, hub.ManagementProxy.CallCount);
        Assert.Same(order, hub.ManagementProxy.Args![0]);
    }

    [Fact]
    public async Task CreateOrderAsync_EmptyItems_IsRejected()
    {
        using var db = TestDb.CreateContext();
        var hub = new FakeHubContext();
        var service = new OrderService(db, hub);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateOrderAsync(new Order { CustomerName = "Guest" }, Array.Empty<OrderItem>()));

        Assert.Contains("at least one item", error.Message);
        await AssertNoOrderOrStockSideEffectsAsync(db, hub);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-25)]
    public async Task CreateOrderAsync_NonPositiveQuantity_IsRejected(int quantity)
    {
        using var db = TestDb.CreateContext();
        var hub = new FakeHubContext();
        var service = new OrderService(db, hub);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateOrderAsync(
                new Order { CustomerName = "Guest" },
                new[] { new OrderItem { ProductId = 1, Quantity = quantity } }));

        Assert.Contains("greater than zero", error.Message);
        await AssertNoOrderOrStockSideEffectsAsync(db, hub);
    }

    [Fact]
    public async Task CreateOrderAsync_DuplicateProduct_IsRejected()
    {
        using var db = TestDb.CreateContext();
        var hub = new FakeHubContext();
        var service = new OrderService(db, hub);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateOrderAsync(
                new Order { CustomerName = "Guest" },
                new[]
                {
                    new OrderItem { ProductId = 1, Quantity = 1 },
                    new OrderItem { ProductId = 1, Quantity = 2 }
                }));

        Assert.Contains("same product cannot appear more than once", error.Message);
        await AssertNoOrderOrStockSideEffectsAsync(db, hub);
    }

    [Fact]
    public async Task CreateOrderAsync_InactiveProduct_IsRejected()
    {
        using var db = TestDb.CreateContext();
        var laptop = await db.Products.SingleAsync(p => p.Id == 1);
        laptop.IsActive = false;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var hub = new FakeHubContext();
        var service = new OrderService(db, hub);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateOrderAsync(
                new Order { CustomerName = "Guest" },
                new[] { new OrderItem { ProductId = 1, Quantity = 1 } }));

        Assert.Contains("not available", error.Message);
        await AssertNoOrderOrStockSideEffectsAsync(db, hub);
    }

    [Fact]
    public async Task CreateOrderAsync_InsufficientStock_IsRejected_WithoutPartialStockChanges()
    {
        using var db = TestDb.CreateContext();
        var hub = new FakeHubContext();
        var service = new OrderService(db, hub);

        // First item has enough stock; second item exceeds stock. Neither should persist.
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateOrderAsync(
                new Order { CustomerName = "Guest" },
                new[]
                {
                    new OrderItem { ProductId = 1, Quantity = 2 },
                    new OrderItem { ProductId = 2, Quantity = 51 }
                }));

        Assert.Contains("Insufficient stock", error.Message);
        await AssertNoOrderOrStockSideEffectsAsync(db, hub);
    }

    [Fact]
    public async Task CreateOrderAsync_MissingProduct_IsRejected()
    {
        using var db = TestDb.CreateContext();
        var hub = new FakeHubContext();
        var service = new OrderService(db, hub);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateOrderAsync(
                new Order { CustomerName = "Guest" },
                new[] { new OrderItem { ProductId = 9999, Quantity = 1 } }));

        Assert.Contains("was not found", error.Message);
        await AssertNoOrderOrStockSideEffectsAsync(db, hub);
    }
}
