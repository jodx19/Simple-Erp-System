using System.Text.Json.Serialization;

namespace SimpleERP.DTOs
{
    public class DailySaleDto
    {
        public System.DateTime Date { get; set; }
        public decimal Amount { get; set; }
    }

    public class DashboardStatsDto
    {
        public int TotalProducts { get; set; }
        public decimal TotalStockValue { get; set; }
        public int OutOfStockCount { get; set; }

        // Order/revenue metrics are only populated for Admin and Manager. The fields
        // are omitted from the JSON entirely for Employee accounts so the API never
        // exposes figures the role is not allowed to read.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public decimal? TodaySales { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? RecentOrdersCount { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public System.Collections.Generic.List<DailySaleDto>? SalesTrends { get; set; }
    }
}
