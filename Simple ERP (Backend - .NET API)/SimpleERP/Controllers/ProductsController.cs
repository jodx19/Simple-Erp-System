using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SimpleERP.Data;
using SimpleERP.DTOs;
using SimpleERP.Models;

namespace SimpleERP.Controllers
{
    [Authorize]
    public class ProductsController : BaseApiController
    {
        private const string DefaultCategoryName = "General";

        private readonly ApplicationDbContext _context;

        public ProductsController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet("stats")]
        public async Task<ActionResult<DashboardStatsDto>> GetStats()
        {
            // Real, active-only inventory aggregates. Definitions match
            // DashboardController and the AI snapshot: archived products never count.
            var activeProducts = _context.Products.Where(p => p.IsActive);

            var stats = new DashboardStatsDto
            {
                TotalProducts = await activeProducts.CountAsync(),
                TotalStockValue = await activeProducts.SumAsync(p => p.Price * p.StockQuantity),
                OutOfStockCount = await activeProducts.CountAsync(p => p.StockQuantity <= p.LowStockThreshold)
            };
            return Ok(stats);
        }

        // Returns active and archived products so the UI status filter and
        // activate/deactivate actions work. POS filters inactive rows client-side.
        [HttpGet]
        public async Task<ActionResult<IEnumerable<ProductReadDto>>> GetProducts()
        {
            return Ok(await ProjectProducts(_context.Products).OrderBy(p => p.Name).ToListAsync());
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<ProductReadDto>> GetProduct(int id)
        {
            var product = await ProjectProducts(_context.Products).FirstOrDefaultAsync(p => p.Id == id);
            if (product == null) return NotFound();
            return product;
        }

        [HttpPost]
        [Authorize(Roles = "Admin,Manager")]
        [ProducesResponseType(typeof(ProductReadDto), StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<ActionResult<ProductReadDto>> CreateProduct(ProductCreateDto request)
        {
            var sku = (request.Sku ?? string.Empty).Trim();

            if (string.IsNullOrEmpty(sku))
            {
                // Empty SKU used to collide on the unique index; generate one instead.
                sku = await GenerateUniqueSkuAsync();
            }
            else if (await _context.Products.AnyAsync(p => p.SKU == sku))
            {
                return Conflict(new { message = $"SKU '{sku}' is already used by another product." });
            }

            var categoryId = await ResolveCategoryIdAsync(request.CategoryId);
            if (categoryId == null)
                return BadRequest(new { message = "The selected category does not exist." });

            var supplierId = request.SupplierId is > 0 ? request.SupplierId : null;
            if (!await IsSupplierValidAsync(supplierId))
                return BadRequest(new { message = "The selected supplier does not exist." });

            var product = new Product
            {
                Name = request.Name.Trim(),
                SKU = sku,
                Barcode = string.IsNullOrWhiteSpace(request.Barcode) ? null : request.Barcode.Trim(),
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                Price = request.Price,
                StockQuantity = request.StockQuantity,
                LowStockThreshold = request.LowStockThreshold,
                CategoryId = categoryId.Value,
                SupplierId = supplierId,
                ImageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim(),
                IsActive = request.IsActive
            };

            _context.Products.Add(product);
            await _context.SaveChangesAsync();

            _context.ActivityLogs.Add(new ActivityLog
            {
                Action = "Created Product",
                EntityName = product.Name,
                UserId = GetUserId()
            });
            await _context.SaveChangesAsync();

            var created = await ProjectProducts(_context.Products)
                .FirstAsync(p => p.Id == product.Id);

            return CreatedAtAction(nameof(GetProduct), new { id = product.Id }, created);
        }

        [HttpPut("{id}")]
        [Authorize(Roles = "Admin,Manager")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<IActionResult> UpdateProduct(int id, ProductCreateDto request)
        {
            var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == id);
            if (product == null) return NotFound();

            var sku = (request.Sku ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(sku))
            {
                // Keep the existing SKU when the client omits it (toggle/archive calls).
                sku = product.SKU;
            }
            else if (!string.Equals(sku, product.SKU, StringComparison.OrdinalIgnoreCase) &&
                     await _context.Products.AnyAsync(p => p.SKU == sku && p.Id != id))
            {
                return Conflict(new { message = $"SKU '{sku}' is already used by another product." });
            }

            var categoryId = await ResolveCategoryIdAsync(request.CategoryId > 0 ? request.CategoryId : product.CategoryId);
            if (categoryId == null)
                return BadRequest(new { message = "The selected category does not exist." });

            var supplierId = request.SupplierId is > 0 ? request.SupplierId : null;
            if (!await IsSupplierValidAsync(supplierId))
                return BadRequest(new { message = "The selected supplier does not exist." });

            // Optimistic concurrency: when the client posts the rowversion it read,
            // a mismatch makes SaveChanges throw DbUpdateConcurrencyException (HTTP 409).
            if (request.RowVersion is { Length: > 0 })
            {
                _context.Entry(product).Property(p => p.RowVersion).OriginalValue = request.RowVersion;
            }

            product.Name = request.Name.Trim();
            product.SKU = sku;
            product.Barcode = string.IsNullOrWhiteSpace(request.Barcode) ? null : request.Barcode.Trim();
            product.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            product.Price = request.Price;
            product.StockQuantity = request.StockQuantity;
            product.LowStockThreshold = request.LowStockThreshold;
            product.CategoryId = categoryId.Value;
            product.SupplierId = supplierId;
            product.ImageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim();
            product.IsActive = request.IsActive;

            _context.ActivityLogs.Add(new ActivityLog
            {
                Action = request.IsActive ? "Updated Product" : "Deactivated Product",
                EntityName = product.Name,
                UserId = GetUserId()
            });

            await _context.SaveChangesAsync();
            return NoContent();
        }

        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin,Manager")]
        public async Task<IActionResult> DeleteProduct(int id)
        {
            var product = await _context.Products.FindAsync(id);
            if (product == null) return NotFound();

            // Soft delete for professional app
            product.IsActive = false;

            _context.ActivityLogs.Add(new ActivityLog
            {
                Action = "Deleted Product (Soft)",
                EntityName = product.Name,
                UserId = GetUserId()
            });
            await _context.SaveChangesAsync();
            return NoContent();
        }

        private static IQueryable<ProductReadDto> ProjectProducts(IQueryable<Product> query)
        {
            return query.AsNoTracking().Select(p => new ProductReadDto
            {
                Id = p.Id,
                Name = p.Name,
                Sku = p.SKU,
                Barcode = p.Barcode,
                Description = p.Description,
                Price = p.Price,
                StockQuantity = p.StockQuantity,
                LowStockThreshold = p.LowStockThreshold,
                CategoryId = p.CategoryId,
                SupplierId = p.SupplierId,
                ImageUrl = p.ImageUrl,
                CreatedDate = p.CreatedDate,
                IsActive = p.IsActive,
                RowVersion = p.RowVersion,
                Category = p.Category == null ? null : new CategorySummaryDto
                {
                    Id = p.Category.Id,
                    Name = p.Category.Name
                },
                Supplier = p.Supplier == null ? null : new SupplierSummaryDto
                {
                    Id = p.Supplier.Id,
                    Name = p.Supplier.Name
                }
            });
        }

        private async Task<string> GenerateUniqueSkuAsync()
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                var candidate = "SKU-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
                if (!await _context.Products.AnyAsync(p => p.SKU == candidate))
                    return candidate;
            }

            // Extremely unlikely fallback: full GUID keeps the unique index satisfiable.
            return "SKU-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        }

        private async Task<int?> ResolveCategoryIdAsync(int requestedCategoryId)
        {
            if (requestedCategoryId > 0)
            {
                return await _context.Categories.AnyAsync(c => c.Id == requestedCategoryId)
                    ? requestedCategoryId
                    : null;
            }

            var existingId = await _context.Categories
                .OrderBy(c => c.Id)
                .Select(c => (int?)c.Id)
                .FirstOrDefaultAsync();

            if (existingId.HasValue) return existingId.Value;

            var fallback = new Category { Name = DefaultCategoryName, Description = "Default category" };
            _context.Categories.Add(fallback);
            await _context.SaveChangesAsync();
            return fallback.Id;
        }

        // True when no supplier is requested or the requested supplier exists.
        private async Task<bool> IsSupplierValidAsync(int? supplierId)
        {
            if (supplierId is null or <= 0) return true;
            return await _context.Suppliers.AnyAsync(s => s.Id == supplierId);
        }
    }
}
