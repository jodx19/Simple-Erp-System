using Microsoft.AspNetCore.Identity;
using SimpleERP.Models;
using Microsoft.EntityFrameworkCore;
using SimpleERP.Data;

namespace SimpleERP
{
    public static class DbInitializer
    {
        public static async Task SeedAsync(IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<int>>>();

            // 1. Ensure Roles
            var roles = new[] { "Admin", "Manager", "Employee" };
            foreach (var role in roles)
            {
                if (!await roleManager.RoleExistsAsync(role))
                {
                    await roleManager.CreateAsync(new IdentityRole<int> { Name = role, NormalizedName = role.ToUpperInvariant() });
                }
            }

            // 2. Ensure Demo Accounts - create only if seeding is enabled (controlled by configuration)
            var config = scope.ServiceProvider.GetService<IConfiguration>();
            var enableSeed = config?.GetValue<bool>("Seed:Enable") ?? false;
            if (enableSeed)
            {
                // Admin Account
                var adminEmail = "admin@erp.com";
                var adminUser = await userManager.FindByEmailAsync(adminEmail);
                if (adminUser == null)
                {
                    adminUser = new ApplicationUser
                    {
                        UserName = "admin",
                        Email = adminEmail,
                        FullName = "System Administrator",
                        EmailConfirmed = true,
                        IsActive = true
                    };
                    await userManager.CreateAsync(adminUser, "Admin123!");
                    await userManager.AddToRoleAsync(adminUser, "Admin");
                }

                // Manager Account
                var managerEmail = "manager@erp.com";
                var managerUser = await userManager.FindByEmailAsync(managerEmail);
                if (managerUser == null)
                {
                    managerUser = new ApplicationUser
                    {
                        UserName = "manager",
                        Email = managerEmail,
                        FullName = "Department Manager",
                        EmailConfirmed = true,
                        IsActive = true
                    };
                    await userManager.CreateAsync(managerUser, "Manager123!");
                    await userManager.AddToRoleAsync(managerUser, "Manager");
                }

                // Employee Account
                var employeeEmail = "employee@erp.com";
                var employeeUser = await userManager.FindByEmailAsync(employeeEmail);
                if (employeeUser == null)
                {
                    employeeUser = new ApplicationUser
                    {
                        UserName = "employee",
                        Email = employeeEmail,
                        FullName = "Staff Employee",
                        EmailConfirmed = true,
                        IsActive = true
                    };
                    await userManager.CreateAsync(employeeUser, "Employee123!");
                    await userManager.AddToRoleAsync(employeeUser, "Employee");
                }
            }

            // 3. Ensure Company Settings
            if (!await context.CompanySettings.AnyAsync())
            {
                context.CompanySettings.Add(new CompanySettings
                {
                    CompanyName = "Simple ERP",
                    Currency = "USD",
                    Address = "123 ERP St."
                });
                await context.SaveChangesAsync();
            }

            // 4. Optional demo catalogue. Opt-in only (Seed:DemoData), so a real
            // deployment never receives sample products, suppliers or orders.
            var seedDemoData = config?.GetValue<bool>("Seed:DemoData") ?? false;
            if (enableSeed && seedDemoData)
            {
                await SeedDemoDataAsync(context);
            }
        }

        /// <summary>
        /// Adds a small, realistic demo catalogue plus historical orders so the
        /// dashboard/charts have real data to display. Every record is matched on a
        /// stable natural key first, so running this on every startup is idempotent
        /// and never duplicates or overwrites existing rows.
        /// </summary>
        internal static async Task SeedDemoDataAsync(ApplicationDbContext context)
        {
            // --- Categories (matched by name) ---
            var categoryNames = new[] { "Electronics", "Accessories", "Office Supplies", "Office Furniture" };
            var categories = new Dictionary<string, Category>();

            foreach (var name in categoryNames)
            {
                var category = await context.Categories.FirstOrDefaultAsync(c => c.Name == name);
                if (category == null)
                {
                    category = new Category { Name = name };
                    context.Categories.Add(category);
                }
                categories[name] = category;
            }
            await context.SaveChangesAsync();

            // --- Suppliers (matched by email) ---
            var supplierSeeds = new[]
            {
                new Supplier
                {
                    Name = "TechSource Distribution",
                    ContactPerson = "Layla Hassan",
                    Email = "suppliers.techsource@example.com",
                    PhoneNumber = "+20 100 111 2233",
                    Address = "12 Industrial Zone, Cairo",
                    SupplyCategory = "Electronics",
                    LeadTimeDays = 4,
                    Rating = 4.5m,
                    OutstandingDebts = 1200m,
                    TotalPaid = 8000m,
                    LastOrderDate = DateTime.UtcNow.AddDays(-3),
                    IsActive = true
                },
                new Supplier
                {
                    Name = "OfficeLine Supplies",
                    ContactPerson = "Omar Farouk",
                    Email = "suppliers.officeline@example.com",
                    PhoneNumber = "+20 100 444 5566",
                    Address = "8 Market Street, Giza",
                    SupplyCategory = "Office Supplies",
                    LeadTimeDays = 2,
                    Rating = 4.2m,
                    OutstandingDebts = 0m,
                    TotalPaid = 3400m,
                    LastOrderDate = DateTime.UtcNow.AddDays(-1),
                    IsActive = true
                },
                new Supplier
                {
                    Name = "Comfort Furnishings",
                    ContactPerson = "Sara Adel",
                    Email = "suppliers.comfort@example.com",
                    PhoneNumber = "+20 100 777 8899",
                    Address = "45 Design District, Alexandria",
                    SupplyCategory = "Office Furniture",
                    LeadTimeDays = 9,
                    Rating = 3.4m,
                    OutstandingDebts = 5200m,
                    TotalPaid = 1500m,
                    LastOrderDate = DateTime.UtcNow.AddDays(-12),
                    IsActive = true
                }
            };

            foreach (var seed in supplierSeeds)
            {
                var exists = await context.Suppliers.AnyAsync(s => s.Email == seed.Email);
                if (!exists)
                {
                    context.Suppliers.Add(seed);
                }
            }
            await context.SaveChangesAsync();

            // --- Customers (matched by email) ---
            var customerSeeds = new[]
            {
                new Customer { Name = "Nour Ibrahim", Email = "customers.nour@example.com", Phone = "+20 101 000 1111", Address = "Nasr City, Cairo", LoyaltyPoints = 6200, CreatedAt = DateTime.UtcNow.AddDays(-9) },
                new Customer { Name = "Ahmed Samir", Email = "customers.ahmed@example.com", Phone = "+20 101 000 2222", Address = "Dokki, Giza", LoyaltyPoints = 3100, CreatedAt = DateTime.UtcNow.AddDays(-7) },
                new Customer { Name = "Mona Khalil", Email = "customers.mona@example.com", Phone = "+20 101 000 3333", Address = "Maadi, Cairo", LoyaltyPoints = 950, CreatedAt = DateTime.UtcNow.AddDays(-4) },
                new Customer { Name = "Yousef Adel", Email = "customers.yousef@example.com", Phone = "+20 101 000 4444", Address = "Smouha, Alexandria", LoyaltyPoints = 240, CreatedAt = DateTime.UtcNow.AddDays(-2) },
                new Customer { Name = "Laila Mostafa", Email = "customers.laila@example.com", Phone = "+20 101 000 5555", Address = "Zamalek, Cairo", LoyaltyPoints = 1800, CreatedAt = DateTime.UtcNow.AddDays(-1) }
            };

            foreach (var seed in customerSeeds)
            {
                var exists = await context.Customers.AnyAsync(c => c.Email == seed.Email);
                if (!exists)
                {
                    context.Customers.Add(seed);
                }
            }
            await context.SaveChangesAsync();

            var customersByEmail = await context.Customers
                .Where(c => customerSeeds.Select(s => s.Email!).Contains(c.Email!))
                .ToDictionaryAsync(c => c.Email!, c => c);

            // --- Products (matched by SKU) ---
            var supplierList = await context.Suppliers.ToListAsync();
            Supplier? Supplier(string email) => supplierList.FirstOrDefault(s => s.Email == email);

            var productSeeds = new[]
            {
                new Product { Name = "ProBook 14 Laptop", SKU = "DEMO-LAP-001", Price = 899.99m, StockQuantity = 24, LowStockThreshold = 5, CategoryId = categories["Electronics"].Id, SupplierId = Supplier("suppliers.techsource@example.com")?.Id, IsActive = true },
                new Product { Name = "27\" LED Monitor", SKU = "DEMO-MON-001", Price = 249.00m, StockQuantity = 15, LowStockThreshold = 5, CategoryId = categories["Electronics"].Id, SupplierId = Supplier("suppliers.techsource@example.com")?.Id, IsActive = true },
                new Product { Name = "Wireless Mouse", SKU = "DEMO-MOU-001", Price = 24.99m, StockQuantity = 120, LowStockThreshold = 20, CategoryId = categories["Accessories"].Id, SupplierId = Supplier("suppliers.techsource@example.com")?.Id, IsActive = true },
                new Product { Name = "Mechanical Keyboard", SKU = "DEMO-KEY-001", Price = 79.50m, StockQuantity = 8, LowStockThreshold = 10, CategoryId = categories["Accessories"].Id, SupplierId = Supplier("suppliers.techsource@example.com")?.Id, IsActive = true },
                new Product { Name = "A4 Notebook", SKU = "DEMO-NOT-001", Price = 4.75m, StockQuantity = 200, LowStockThreshold = 25, CategoryId = categories["Office Supplies"].Id, SupplierId = Supplier("suppliers.officeline@example.com")?.Id, IsActive = true },
                new Product { Name = "Gel Pen (10 pack)", SKU = "DEMO-PEN-001", Price = 6.20m, StockQuantity = 0, LowStockThreshold = 10, CategoryId = categories["Office Supplies"].Id, SupplierId = Supplier("suppliers.officeline@example.com")?.Id, IsActive = true },
                new Product { Name = "Ergonomic Office Chair", SKU = "DEMO-CHA-001", Price = 189.00m, StockQuantity = 3, LowStockThreshold = 4, CategoryId = categories["Office Furniture"].Id, SupplierId = Supplier("suppliers.comfort@example.com")?.Id, IsActive = true }
            };

            foreach (var seed in productSeeds)
            {
                var exists = await context.Products.AnyAsync(p => p.SKU == seed.SKU);
                if (!exists)
                {
                    context.Products.Add(seed);
                }
            }
            await context.SaveChangesAsync();

            // --- Historical orders (matched by the seed marker in Notes) ---
            const string demoMarker = "Demo order (seeded)";
            if (await context.Orders.AnyAsync(o => o.Notes == demoMarker))
            {
                return;
            }

            var productsBySku = await context.Products
                .Where(p => productSeeds.Select(s => s.SKU).Contains(p.SKU))
                .ToDictionaryAsync(p => p.SKU, p => p);

            Customer? Customer(string email) => customersByEmail.TryGetValue(email, out var c) ? c : null;

            Order BuildOrder(
                string customerEmail,
                OrderStatus status,
                PaymentMethod payment,
                int daysAgo,
                int hour,
                params (string Sku, int Quantity)[] lines)
            {
                var customer = Customer(customerEmail);
                var order = new Order
                {
                    CustomerId = customer?.Id,
                    CustomerName = customer?.Name ?? "Walk-in Customer",
                    Status = status,
                    PaymentMethod = payment,
                    OrderDate = DateTime.UtcNow.Date.AddDays(-daysAgo).AddHours(hour),
                    Notes = demoMarker,
                    Items = new List<OrderItem>()
                };

                foreach (var (sku, quantity) in lines)
                {
                    if (!productsBySku.TryGetValue(sku, out var product)) continue;
                    order.Items.Add(new OrderItem
                    {
                        ProductId = product.Id,
                        Quantity = quantity,
                        UnitPrice = product.Price
                    });
                    order.TotalAmount += product.Price * quantity;
                }

                return order;
            }

            context.Orders.AddRange(
                BuildOrder("customers.nour@example.com", OrderStatus.Delivered, PaymentMethod.Cash, 6, 10, ("DEMO-LAP-001", 1), ("DEMO-MOU-001", 2)),
                BuildOrder("customers.ahmed@example.com", OrderStatus.Delivered, PaymentMethod.CreditCard, 5, 13, ("DEMO-MON-001", 2)),
                BuildOrder("customers.mona@example.com", OrderStatus.Shipped, PaymentMethod.Cash, 4, 11, ("DEMO-CHA-001", 1)),
                BuildOrder("customers.yousef@example.com", OrderStatus.Cancelled, PaymentMethod.Wallet, 3, 15, ("DEMO-NOT-001", 10)),
                BuildOrder("customers.laila@example.com", OrderStatus.Delivered, PaymentMethod.CreditCard, 2, 9, ("DEMO-KEY-001", 2)),
                BuildOrder("customers.nour@example.com", OrderStatus.Shipped, PaymentMethod.Cash, 1, 12, ("DEMO-MOU-001", 5)),
                BuildOrder("customers.ahmed@example.com", OrderStatus.Delivered, PaymentMethod.Cash, 1, 16, ("DEMO-NOT-001", 20), ("DEMO-PEN-001", 5)),
                BuildOrder("customers.mona@example.com", OrderStatus.Pending, PaymentMethod.CreditCard, 0, 9, ("DEMO-MON-001", 1)),
                BuildOrder("customers.laila@example.com", OrderStatus.Pending, PaymentMethod.Cash, 0, 11, ("DEMO-MOU-001", 3)),
                BuildOrder("customers.yousef@example.com", OrderStatus.Processing, PaymentMethod.Cash, 0, 14, ("DEMO-CHA-001", 1)));

            await context.SaveChangesAsync();
        }
    }
}
