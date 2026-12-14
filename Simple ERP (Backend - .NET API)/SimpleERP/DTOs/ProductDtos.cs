using System.ComponentModel.DataAnnotations;

namespace SimpleERP.DTOs
{
    public class ProductCreateDto
    {
        [Required(ErrorMessage = "Product name is required.")]
        [StringLength(100, MinimumLength = 2)]
        public string Name { get; set; } = string.Empty;

        // Optional: when blank the API generates a unique SKU ("SKU-XXXXXXXX").
        [StringLength(50)]
        public string? Sku { get; set; }

        [StringLength(50)]
        public string? Barcode { get; set; }

        [StringLength(500)]
        public string? Description { get; set; }

        [Range(typeof(decimal), "0", "1000000000")]
        public decimal Price { get; set; }

        [Range(0, int.MaxValue)]
        public int StockQuantity { get; set; }

        [Range(0, int.MaxValue)]
        public int LowStockThreshold { get; set; } = 5;

        // Optional: when 0 the default category is used (created on demand).
        public int CategoryId { get; set; }

        public int? SupplierId { get; set; }

        [StringLength(500)]
        public string? ImageUrl { get; set; }

        public bool IsActive { get; set; } = true;

        // Base64 rowversion returned on update for optimistic concurrency.
        public byte[]? RowVersion { get; set; }
    }

    public class ProductReadDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Sku { get; set; } = string.Empty;
        public string? Barcode { get; set; }
        public string? Description { get; set; }
        public decimal Price { get; set; }
        public int StockQuantity { get; set; }
        public int LowStockThreshold { get; set; }
        public int CategoryId { get; set; }
        public int? SupplierId { get; set; }
        public string? ImageUrl { get; set; }
        public DateTime CreatedDate { get; set; }
        public bool IsActive { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();
        public CategorySummaryDto? Category { get; set; }
        public SupplierSummaryDto? Supplier { get; set; }
    }

    public class CategorySummaryDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    public class SupplierSummaryDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }
}
