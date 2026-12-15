using Microsoft.EntityFrameworkCore;
using SimpleERP.Data;
using Microsoft.AspNetCore.SignalR;
using SimpleERP.Hubs;
using SimpleERP.Models;

namespace SimpleERP.Services
{
    public class OrderService
    {
        private readonly ApplicationDbContext _db;
        private readonly IHubContext<OrderHub> _hubContext;

        public OrderService(ApplicationDbContext db, IHubContext<OrderHub> hubContext)
        {
            _db = db;
            _hubContext = hubContext;
        }

        public async Task<Order> CreateOrderAsync(
            Order order,
            IEnumerable<OrderItem> items,
            CancellationToken cancellationToken = default)
        {
            var requestedItems = items?.ToList() ?? new List<OrderItem>();

            if (requestedItems.Count == 0)
                throw new InvalidOperationException("Order must contain at least one item.");

            if (requestedItems.Any(i => i.Quantity <= 0))
                throw new InvalidOperationException("Item quantities must be greater than zero.");

            var duplicatedProductIds = requestedItems
                .GroupBy(i => i.ProductId)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (duplicatedProductIds.Count > 0)
                throw new InvalidOperationException("The same product cannot appear more than once in an order.");

            // The DbContext is configured with EnableRetryOnFailure(), and EF Core forbids
            // user-initiated transactions unless they run inside the configured execution
            // strategy. Wrapping the whole transaction keeps retries and rollbacks safe.
            var strategy = _db.Database.CreateExecutionStrategy();

            return await strategy.ExecuteAsync(async () =>
            {
                // The delegate can run again if the strategy retries, so start from a clean
                // tracker and recreate the order items instead of re-adding tracked entities.
                _db.ChangeTracker.Clear();

                // Relational providers (SQL Server in production) run the order + stock
                // update atomically inside a transaction. Non-relational providers such
                // as EF Core InMemory (used only by unit tests) do not support transactions.
                var useTransaction = _db.Database.IsRelational();
                await using var transaction = useTransaction
                    ? await _db.Database.BeginTransactionAsync(cancellationToken)
                    : null;

                try
                {
                    var productIds = requestedItems.Select(i => i.ProductId).ToList();

                    // Batch load products (avoids the previous N+1 query per item).
                    var products = await _db.Products
                        .Where(p => productIds.Contains(p.Id))
                        .ToDictionaryAsync(p => p.Id, cancellationToken);

                    var orderItems = new List<OrderItem>(requestedItems.Count);
                    decimal total = 0m;

                    foreach (var requested in requestedItems)
                    {
                        if (!products.TryGetValue(requested.ProductId, out var product))
                            throw new InvalidOperationException($"Product {requested.ProductId} was not found.");

                        if (!product.IsActive)
                            throw new InvalidOperationException($"Product '{product.Name}' is not available.");

                        if (product.StockQuantity < requested.Quantity)
                            throw new InvalidOperationException($"Insufficient stock for {product.Name}");

                        var orderItem = new OrderItem
                        {
                            ProductId = product.Id,
                            Quantity = requested.Quantity,
                            // Snapshot the server-side price; ignore any client-supplied price.
                            UnitPrice = product.Price
                        };

                        total += orderItem.UnitPrice * orderItem.Quantity;

                        // Product.RowVersion is a concurrency token, so SaveChanges will fail
                        // with DbUpdateConcurrencyException if another sale changed this row.
                        product.StockQuantity -= orderItem.Quantity;

                        orderItems.Add(orderItem);
                    }

                    // Reset identity in case a previous attempt was rolled back and retried.
                    order.Id = 0;
                    order.TotalAmount = total;
                    order.Items = orderItems;

                    _db.Orders.Add(order);
                    await _db.SaveChangesAsync(cancellationToken); // assigns Order.Id

                    foreach (var item in orderItems)
                    {
                        _db.StockAdjustments.Add(new StockAdjustment
                        {
                            ProductId = item.ProductId,
                            QuantityChanged = -item.Quantity,
                            AdjustmentType = StockAdjustmentType.Sale,
                            Reason = $"Order {order.Id}",
                            UserId = order.UserId // Record who made the sale
                        });
                    }

                    await _db.SaveChangesAsync(cancellationToken); // persists adjustments
                    if (transaction is not null)
                    {
                        await transaction.CommitAsync(cancellationToken);
                    }

                    // Notify management only (Admin/Manager group); never all clients.
                    await _hubContext.Clients.Group(OrderHub.ManagementGroup)
                        .SendAsync("NewOrderReceived", order, cancellationToken);

                    return order;
                }
                catch
                {
                    // Dispose would roll back anyway, but an explicit rollback keeps the
                    // behavior obvious and releases the transaction before the exception
                    // reaches the execution strategy / controller.
                    if (transaction is not null)
                    {
                        try
                        {
                            await transaction.RollbackAsync(cancellationToken);
                        }
                        catch
                        {
                            // Preserve the original exception if rollback itself fails.
                        }
                    }

                    throw;
                }
            });
        }
    }
}
