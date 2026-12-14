using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using SimpleERP.Data;
using Microsoft.AspNetCore.Identity;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Ensure configuration is loaded from appsettings, environment-specific file and environment variables
builder.Configuration.AddEnvironmentVariables();

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<AuditSaveChangesInterceptor>();
builder.Services.AddHealthChecks();

// Add HttpContextAccessor (used by Audit interceptor)
builder.Services.AddHttpContextAccessor();

// Register AuditSaveChangesInterceptor
builder.Services.AddScoped<AuditSaveChangesInterceptor>();

// Add Identity
builder.Services.AddIdentity<SimpleERP.Models.ApplicationUser, Microsoft.AspNetCore.Identity.IdentityRole<int>>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequiredLength = 6;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

// Ensure Identity doesn't redirect to /Account/Login in Web API
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return System.Threading.Tasks.Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return System.Threading.Tasks.Task.CompletedTask;
    };
});

// Configure CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAngular", policy =>
    {
        // Read allowed origins from configuration (supports environment variables)
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? new[] { "http://localhost:4200" };
        policy.AllowAnyHeader()
              .AllowAnyMethod()
              .WithOrigins(origins)
              .AllowCredentials(); // Required for SignalR
    });
});

// Configure DbContext with interceptor
builder.Services.AddDbContext<ApplicationDbContext>((sp, options) =>
{
    var conn = builder.Configuration.GetConnectionString("DefaultConnection");
    // Use SQL Server with transient fault handling enabled
    options.UseSqlServer(conn, sqlOptions => sqlOptions.EnableRetryOnFailure())
           .AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>());
});

// Register domain services
builder.Services.AddScoped<SimpleERP.Services.OrderService>();

// AI assistant: settings are configuration driven (Ai__ApiKey etc.) and parsed
// defensively so a bad hosting value cannot break the endpoint at startup.
var aiSettings = SimpleERP.Services.Ai.AiSettings.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(aiSettings);

builder.Services.AddHttpClient<SimpleERP.Services.Ai.IAiChatProvider, SimpleERP.Services.Ai.HttpAiChatProvider>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(aiSettings.TimeoutSeconds);
});

builder.Services.AddScoped<SimpleERP.Services.Ai.ErpSnapshotBuilder>();
builder.Services.AddScoped<SimpleERP.Services.Ai.IAiAssistantService, SimpleERP.Services.Ai.AiAssistantService>();

// Configure JWT Authentication
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
})
    .AddJwtBearer(options =>
    {
        var secret = builder.Configuration["Jwt:Secret"] ?? builder.Configuration["Jwt:Key"]; // support legacy key name
        if (string.IsNullOrEmpty(secret))
        {
            throw new InvalidOperationException("JWT secret is not configured. Set Jwt:Secret or environment variable Jwt__Secret.");
        }

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret))
        };

        // Browsers cannot set an Authorization header on a WebSocket handshake, so
        // SignalR clients pass the JWT as ?access_token=... on the hub URL.
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];

                if (!string.IsNullOrEmpty(accessToken) &&
                    context.HttpContext.Request.Path.StartsWithSegments("/hubs/orders"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            }
        };
    });

// Configure Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Simple ERP API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Authorization header using the Bearer scheme. Example: \"Authorization: Bearer {token}\"",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            new string[] {}
        }
    });
});

var app = builder.Build();

// Apply migrations only in Development or when explicitly enabled via configuration
var env = app.Environment;
var applyMigrations = builder.Configuration.GetValue<bool>("Database:ApplyMigrations");
if (env.IsDevelopment() || applyMigrations)
{
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Database.Migrate();
    }
}

// Seed roles and demo users only in Development or when explicitly enabled
var enableSeed = builder.Configuration.GetValue<bool>("Seed:Enable");
if (env.IsDevelopment() || enableSeed)
{
    await SimpleERP.DbInitializer.SeedAsync(app.Services);
}

// Configure the HTTP request pipeline.
// Concurrency middleware should catch concurrency exceptions and return 409
app.UseMiddleware<SimpleERP.Middleware.ConcurrencyExceptionMiddleware>();
app.UseMiddleware<SimpleERP.Middleware.ExceptionMiddleware>();

// Enable Swagger only for Development or when explicitly enabled
if (env.IsDevelopment() || builder.Configuration.GetValue<bool>("Swagger:Enable"))
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Simple ERP API v1");
        c.RoutePrefix = "swagger";
    });
}

// Commented out to avoid "Failed to determine the https port" warning while testing over HTTP
// app.UseHttpsRedirection();

// CORS must be applied before authentication/authorization
app.UseCors("AllowAngular");

app.UseAuthentication();
app.UseAuthorization();

// Health check endpoint
app.MapHealthChecks("/health");

app.MapControllers();
app.MapHub<SimpleERP.Hubs.OrderHub>("/hubs/orders");

app.Run();
