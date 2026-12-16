using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SimpleERP.Data;
using SimpleERP.DTOs;

namespace SimpleERP.Controllers
{
    [Authorize]
    public class DashboardController : BaseApiController
    {
        private readonly ApplicationDbContext _db;

        public DashboardController(ApplicationDbContext db)
        {
            _db = db;
        }

        [HttpGet]
        public async Task<ActionResult<DashboardStatsDto>> GetStats()
        {
            // Canonical inventory definition (shared with the AI snapshot and the
            // Products screen): only active products count toward catalogue totals,
            // stock valuation and stock alerts. Archived products are excluded.
            var activeProducts = _db.Products.Where(p => p.IsActive);

            var totalProducts = await activeProducts.CountAsync();
            var totalStockValue = await activeProducts.SumAsync(p => p.Price * p.StockQuantity);
            var outOfStock = await activeProducts.CountAsync(p => p.StockQuantity <= p.LowStockThreshold);

            var stats = new DashboardStatsDto
            {
                TotalProducts = totalProducts,
                TotalStockValue = totalStockValue,
                OutOfStockCount = outOfStock
            };

            // Revenue and order metrics are Admin/Manager-only. For any other role the
            // fields stay null and are omitted from the payload (see DashboardStatsDto).
            var canViewOperations = User.IsInRole("Admin") || User.IsInRole("Manager");
            if (!canViewOperations)
            {
                return Ok(stats);
            }

            var today = DateTime.UtcNow.Date;
            stats.TodaySales = await _db.Orders
                .Where(o => o.OrderDate >= today)
                .SumAsync(o => (decimal?)o.TotalAmount) ?? 0m;

            // "Daily Orders" means orders placed today, not the last seven days.
            stats.RecentOrdersCount = await _db.Orders
                .CountAsync(o => o.OrderDate >= today);

            // Weekly trend (last 7 calendar days including today).
            var lastWeek = today.AddDays(-6);
            stats.SalesTrends = await _db.Orders
                .Where(o => o.OrderDate >= lastWeek)
                .GroupBy(o => o.OrderDate.Date)
                .Select(g => new DailySaleDto
                {
                    Date = g.Key,
                    Amount = g.Sum(x => x.TotalAmount)
                })
                .OrderBy(t => t.Date)
                .ToListAsync();

            return Ok(stats);
        }
    }
}
