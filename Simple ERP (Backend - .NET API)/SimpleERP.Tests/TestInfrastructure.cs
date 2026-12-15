using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SimpleERP.Data;
using SimpleERP.Hubs;
using SimpleERP.Models;

namespace SimpleERP.Tests;

internal static class TestDb
{
    public static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"simple-erp-tests-{Guid.NewGuid():N}")
            .Options;

        var db = new ApplicationDbContext(options);
        db.Database.EnsureCreated();
        return db;
    }

    public static async Task<Order> SeedOrderAsync(
        ApplicationDbContext db,
        string customerName = "Confidential Buyer",
        decimal totalAmount = 2475m)
    {
        var customer = new Customer
        {
            Name = "Secret Customer",
            Email = "secret@example.com",
            IsActive = true
        };
        db.Customers.Add(customer);

        var order = new Order
        {
            CustomerName = customerName,
            CustomerId = customer.Id,
            TotalAmount = totalAmount,
            OrderDate = DateTime.UtcNow,
            Status = OrderStatus.Pending,
            PaymentMethod = PaymentMethod.Cash,
            UserId = 1
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return order;
    }
}

internal sealed class RecordingClientProxy : IClientProxy
{
    public string? Method { get; private set; }
    public object?[]? Args { get; private set; }
    public int CallCount { get; private set; }

    public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
    {
        CallCount++;
        Method = method;
        Args = args;
        return Task.CompletedTask;
    }
}

internal sealed class FakeHubContext : IHubContext<OrderHub>
{
    private readonly NoopClientProxy _noop = new();

    public RecordingClientProxy ManagementProxy { get; } = new();
    public string? LastGroup { get; private set; }

    public IHubClients Clients { get; }
    public IGroupManager Groups { get; } = new FakeGroupManager();

    public FakeHubContext()
    {
        Clients = new FakeHubClients(this);
    }

    private sealed class FakeHubClients : IHubClients
    {
        private readonly FakeHubContext _owner;

        public FakeHubClients(FakeHubContext owner) => _owner = owner;

        public IClientProxy All => _owner._noop;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => _owner._noop;
        public IClientProxy Client(string connectionId) => _owner._noop;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => _owner._noop;

        public IClientProxy Group(string groupName)
        {
            _owner.LastGroup = groupName;
            return _owner.ManagementProxy;
        }

        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => _owner._noop;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => _owner._noop;
        public IClientProxy User(string userId) => _owner._noop;
        public IClientProxy Users(IReadOnlyList<string> userIds) => _owner._noop;
    }

    private sealed class NoopClientProxy : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class FakeGroupManager : IGroupManager
    {
        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
