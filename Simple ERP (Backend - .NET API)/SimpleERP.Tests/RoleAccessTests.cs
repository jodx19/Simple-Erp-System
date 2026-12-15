using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using SimpleERP.Controllers;
using SimpleERP.Services.Ai;
using Xunit;

namespace SimpleERP.Tests;

public class RoleAccessTests
{
    [Fact]
    public void OrdersController_CreateOrder_AllowsAdminManagerAndEmployee()
    {
        var attribute = typeof(OrdersController)
            .GetMethod(nameof(OrdersController.CreateOrder))!
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal("Admin,Manager,Employee", attribute!.Roles);
    }

    [Theory]
    [InlineData(nameof(OrdersController.GetOrders))]
    [InlineData(nameof(OrdersController.GetOrder))]
    public void OrdersController_ReadEndpoints_AreRestrictedToAdminAndManager(string methodName)
    {
        var attribute = typeof(OrdersController)
            .GetMethod(methodName)!
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal("Admin,Manager", attribute!.Roles);
    }

    [Fact]
    public void ReportsController_IsRestrictedToAdminAndManager()
    {
        var attribute = typeof(ReportsController)
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal("Admin,Manager", attribute!.Roles);
    }

    [Fact]
    public void AiController_Diagnostics_IsAdminOnly()
    {
        var attribute = typeof(AiController)
            .GetMethod(nameof(AiController.Diagnostics))!
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal("Admin", attribute!.Roles);
    }

    [Fact]
    public async Task Snapshot_Admin_ReceivesFullRoleScopedContext()
    {
        using var db = TestDb.CreateContext();
        await TestDb.SeedOrderAsync(db);
        db.ActivityLogs.Add(new Models.ActivityLog
        {
            UserId = 1,
            Action = "Created",
            EntityName = "Order",
            Timestamp = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var snapshot = await new ErpSnapshotBuilder(db).BuildAsync("Admin", CancellationToken.None);

        Assert.True(snapshot.CanViewOperations);
        Assert.True(snapshot.CanViewUsers);
        Assert.True(snapshot.CanViewLogs);
        Assert.True(snapshot.CanViewSettings);
        Assert.NotNull(snapshot.Users);
        Assert.Equal(1, snapshot.Users!.TotalUsers);
        Assert.Equal(1, snapshot.TotalOrders);
        Assert.Equal(2475m, snapshot.TotalRevenue);
        Assert.Equal(1, snapshot.ActivityLogCount);
        Assert.NotNull(snapshot.CompanyName);

        Assert.Contains("Modify Authority", snapshot.RoleGuide);
        Assert.Contains("no Reports menu screen", snapshot.RoleGuide);
        Assert.Contains("Role guide (ONLY documented UI/workflow facts)", snapshot.PromptContext);
        Assert.Contains("Activity log (Admin only)", snapshot.PromptContext);
        Assert.Contains("Company settings (Admin only)", snapshot.PromptContext);
        Assert.Contains("Confidential Buyer", snapshot.PromptContext);
    }

    [Fact]
    public async Task Snapshot_Manager_GetsOperations_ButNoAdminOnlyData()
    {
        using var db = TestDb.CreateContext();
        await TestDb.SeedOrderAsync(db);

        var snapshot = await new ErpSnapshotBuilder(db).BuildAsync("Manager", CancellationToken.None);

        Assert.True(snapshot.CanViewOperations);
        Assert.False(snapshot.CanViewUsers);
        Assert.False(snapshot.CanViewLogs);
        Assert.False(snapshot.CanViewSettings);
        Assert.Null(snapshot.Users);
        Assert.Null(snapshot.CompanyName);
        Assert.Empty(snapshot.RecentActivity);
        Assert.Equal(1, snapshot.TotalOrders);
        Assert.Equal(2475m, snapshot.TotalRevenue);
        Assert.Contains("Team Management, Activity Trail and Settings are Admin-only", snapshot.RoleGuide);

        Assert.DoesNotContain("Users summary (Admin only", snapshot.PromptContext);
        Assert.DoesNotContain("Company settings (Admin only)", snapshot.PromptContext);
        Assert.DoesNotContain("Activity log (Admin only)", snapshot.PromptContext);
        Assert.Contains("Users/team data is NOT available for this role", snapshot.PromptContext);
    }

    [Fact]
    public async Task Snapshot_Employee_GetsCatalogOnly_NoOrdersRevenueCustomersOrAdminData()
    {
        using var db = TestDb.CreateContext();
        await TestDb.SeedOrderAsync(db);

        var snapshot = await new ErpSnapshotBuilder(db).BuildAsync("Employee", CancellationToken.None);

        Assert.False(snapshot.CanViewOperations);
        Assert.False(snapshot.CanViewUsers);
        Assert.False(snapshot.CanViewLogs);
        Assert.False(snapshot.CanViewSettings);
        Assert.Equal(2, snapshot.ActiveProductCount);
        Assert.NotEmpty(snapshot.Products);
        Assert.Equal(0, snapshot.TotalOrders);
        Assert.Equal(0m, snapshot.TotalRevenue);
        Assert.Empty(snapshot.RecentOrders);
        Assert.Empty(snapshot.TopProducts);
        Assert.Empty(snapshot.Customers);
        Assert.Empty(snapshot.Suppliers);
        Assert.Null(snapshot.Users);
        Assert.Equal(0, snapshot.ActivityLogCount);
        Assert.Null(snapshot.CompanyName);

        Assert.Contains("Order, revenue, report, customer and supplier data are NOT available for this role", snapshot.PromptContext);
        Assert.DoesNotContain("Confidential Buyer", snapshot.PromptContext);
        Assert.DoesNotContain("Secret Customer", snapshot.PromptContext);
        Assert.Contains("no Reports menu screen", snapshot.RoleGuide);
        Assert.Contains("hidden for Employee accounts", snapshot.RoleGuide);
        Assert.Contains("hidden", snapshot.RoleGuide);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Manager")]
    [InlineData("Employee")]
    public async Task RoleGuide_StrictlyDocumentsOnlyUiFacts(string role)
    {
        using var db = TestDb.CreateContext();
        var snapshot = await new ErpSnapshotBuilder(db).BuildAsync(role, CancellationToken.None);

        Assert.Contains("the ONLY UI facts", snapshot.RoleGuide);
        Assert.Contains("Never describe controls, filters, steps", snapshot.RoleGuide);
        Assert.Contains("Reports API", snapshot.RoleGuide);
        Assert.Contains("no Reports menu screen", snapshot.RoleGuide);
        Assert.DoesNotContain("Reports (", snapshot.RoleGuide);
        Assert.Contains("Complete Purchase", snapshot.RoleGuide);
        Assert.Contains("Search Items", snapshot.RoleGuide);
    }
}
