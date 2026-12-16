using Microsoft.Extensions.Logging.Abstractions;
using SimpleERP.DTOs;
using SimpleERP.Services.Ai;
using Xunit;

namespace SimpleERP.Tests;

public class AiAssistantServiceTests
{
    private sealed class FakeAiChatProvider : IAiChatProvider
    {
        public string ProviderName => "FakeProvider";
        public string ModelName => "fake-model";
        public bool IsConfigured { get; set; } = true;
        public int CallCount { get; private set; }
        public AiCompletionRequest? LastRequest { get; private set; }
        public AiCompletionResult Result { get; set; } = AiCompletionResult.Success("Provider answer");

        public Task<AiCompletionResult> CompleteAsync(AiCompletionRequest request, CancellationToken cancellationToken)
        {
            CallCount++;
            LastRequest = request;
            return Task.FromResult(Result);
        }
    }

    private sealed class TestHost : IDisposable
    {
        public SimpleERP.Data.ApplicationDbContext Db { get; }
        public FakeAiChatProvider Provider { get; }
        public AiAssistantService Service { get; }

        public TestHost(bool providerConfigured = true)
        {
            Db = TestDb.CreateContext();
            TestDb.SeedOrderAsync(Db).GetAwaiter().GetResult();
            Provider = new FakeAiChatProvider { IsConfigured = providerConfigured };
            var settings = new AiSettings
            {
                ApiKey = providerConfigured ? "test-key" : null,
                MaxTokens = 512
            };
            Service = new AiAssistantService(
                Provider,
                new ErpSnapshotBuilder(Db),
                settings,
                NullLogger<AiAssistantService>.Instance);
        }

        public void Dispose() => Db.Dispose();
    }

    [Fact]
    public async Task WorkflowQuestion_English_IsGroundedInRoleGuide_AndNeverCallsProvider()
    {
        using var host = new TestHost(providerConfigured: true);

        var response = await host.Service.AskAsync(
            "How do I make a sale in POS?",
            Array.Empty<AiChatMessageDto>(),
            "Admin",
            CancellationToken.None);

        Assert.True(response.UsedFallback);
        Assert.Equal("local", response.Provider);
        Assert.Equal("rule-based", response.Model);
        Assert.Equal(0, host.Provider.CallCount);
        Assert.Contains("Search Items", response.Reply);
        Assert.Contains("Complete Purchase", response.Reply);
        Assert.Contains("Payment Method", response.Reply);
        Assert.DoesNotContain("Reports", response.Reply);
        Assert.Contains("role guide", response.Notice, StringComparison.OrdinalIgnoreCase);
        // The UI uses this to label the answer as the built-in role guide, not "database".
        Assert.Equal("role-guide", response.AnswerSource);
    }

    [Fact]
    public async Task WorkflowQuestion_Arabic_IsGroundedInRoleGuide_AndNeverCallsProvider()
    {
        using var host = new TestHost(providerConfigured: true);

        var response = await host.Service.AskAsync(
            "كيف أبيع منتج من نقطة البيع POS؟",
            Array.Empty<AiChatMessageDto>(),
            "Employee",
            CancellationToken.None);

        Assert.True(response.UsedFallback);
        Assert.Equal(0, host.Provider.CallCount);
        Assert.Contains("POS", response.Reply);
        Assert.Contains("Search Items", response.Reply);
        Assert.Contains("Complete Purchase", response.Reply);
        Assert.Contains("Payment Method", response.Reply);
        Assert.DoesNotContain("Inventory", response.Reply);
    }

    [Fact]
    public async Task WorkflowQuestion_Reports_ExplainsOnlyReportsApiExists()
    {
        using var host = new TestHost(providerConfigured: true);

        var response = await host.Service.AskAsync(
            "How do I open the Reports screen?",
            Array.Empty<AiChatMessageDto>(),
            "Admin",
            CancellationToken.None);

        Assert.True(response.UsedFallback);
        Assert.Equal(0, host.Provider.CallCount);
        Assert.Contains("no Reports menu screen", response.Reply);
        Assert.Contains("Reports API", response.Reply);
        Assert.DoesNotContain("Reports shows", response.Reply);
    }

    [Fact]
    public async Task WorkflowQuestion_Admin_TeamManagement_UsesOnlyDocumentedActions()
    {
        using var host = new TestHost(providerConfigured: true);

        var response = await host.Service.AskAsync(
            "How do I change a user's role?",
            Array.Empty<AiChatMessageDto>(),
            "Admin",
            CancellationToken.None);

        Assert.True(response.UsedFallback);
        Assert.Equal(0, host.Provider.CallCount);
        Assert.Contains("Team Management", response.Reply);
        Assert.Contains("Modify Authority", response.Reply);
        Assert.Contains("Make Admin", response.Reply);
        Assert.Contains("placeholder", response.Reply);
    }

    [Fact]
    public async Task WorkflowQuestion_Manager_UserManagement_IsRefusedAsAdminOnly()
    {
        using var host = new TestHost(providerConfigured: true);

        var response = await host.Service.AskAsync(
            "How do I manage users?",
            Array.Empty<AiChatMessageDto>(),
            "Manager",
            CancellationToken.None);

        Assert.True(response.UsedFallback);
        Assert.Equal(0, host.Provider.CallCount);
        Assert.Contains("restricted to Admin", response.Reply);
        Assert.DoesNotContain("Modify Authority", response.Reply);
    }

    [Fact]
    public async Task WorkflowQuestion_Employee_OrdersScreen_IsRefusedWithoutLeakingControls()
    {
        using var host = new TestHost(providerConfigured: true);

        var response = await host.Service.AskAsync(
            "How do I open the Orders screen?",
            Array.Empty<AiChatMessageDto>(),
            "Employee",
            CancellationToken.None);

        Assert.True(response.UsedFallback);
        Assert.Equal(0, host.Provider.CallCount);
        Assert.Contains("not available to Employee", response.Reply);
        Assert.Contains("Admin and Manager", response.Reply);
        Assert.DoesNotContain("Search Customer", response.Reply);
    }

    [Fact]
    public async Task DataQuestion_WhenProviderUnconfigured_UsesSnapshot_AndRespectsEmployeeBoundary()
    {
        using var host = new TestHost(providerConfigured: false);

        var admin = await host.Service.AskAsync(
            "What is today's revenue?",
            Array.Empty<AiChatMessageDto>(),
            "Admin",
            CancellationToken.None);

        Assert.True(admin.UsedFallback);
        Assert.Equal(0, host.Provider.CallCount);
        Assert.Contains("2475.00", admin.Reply);

        var employee = await host.Service.AskAsync(
            "What is today's revenue?",
            Array.Empty<AiChatMessageDto>(),
            "Employee",
            CancellationToken.None);

        Assert.True(employee.UsedFallback);
        Assert.Equal(0, host.Provider.CallCount);
        Assert.DoesNotContain("2475.00", employee.Reply);
        Assert.Contains("Admin and Manager accounts only", employee.Reply);
        Assert.Contains("not Employee accounts", employee.Reply);
    }

    [Fact]
    public async Task HowManyUsers_IsTreatedAsDataQuestion_NotHowTo()
    {
        using var host = new TestHost(providerConfigured: false);

        var response = await host.Service.AskAsync(
            "How many users are there?",
            Array.Empty<AiChatMessageDto>(),
            "Admin",
            CancellationToken.None);

        Assert.True(response.UsedFallback);
        Assert.Equal(0, host.Provider.CallCount);
        Assert.Contains("Users overview", response.Reply);
        Assert.Contains("Admin 1", response.Reply);
        Assert.DoesNotContain("Team Management steps", response.Reply);
    }

    [Fact]
    public async Task DataQuestion_WithProviderConfigured_SendsStrictRoleScopedSystemPrompt()
    {
        using var host = new TestHost(providerConfigured: true);
        host.Provider.Result = AiCompletionResult.Success("  Provider answer  ");

        var response = await host.Service.AskAsync(
            "What is today's revenue?",
            new[]
            {
                new AiChatMessageDto { Role = "user", Content = "Hello" },
                new AiChatMessageDto { Role = "assistant", Content = "Hi" }
            },
            "Admin",
            CancellationToken.None);

        Assert.False(response.UsedFallback);
        Assert.Equal("Provider answer", response.Reply);
        Assert.Equal("FakeProvider", response.Provider);
        Assert.Equal("fake-model", response.Model);
        Assert.Equal("ai", response.AnswerSource);
        Assert.Equal(1, host.Provider.CallCount);

        var request = host.Provider.LastRequest!;
        Assert.Contains("Strict grounding for UI/workflow", request.SystemPrompt);
        Assert.Contains("Role guide (ONLY documented UI/workflow facts)", request.SystemPrompt);
        Assert.Contains("There is no separate Reports menu screen", request.SystemPrompt);
        Assert.Contains("Never invent extra screens", request.SystemPrompt);
        Assert.Contains("The user's role is: Admin", request.SystemPrompt);
        Assert.Contains("Modify Authority", request.SystemPrompt);
        Assert.Contains("USD 2475.00", request.SystemPrompt);
        Assert.Equal("What is today's revenue?", request.Messages[^1].Content);
        Assert.Equal("user", request.Messages[^1].Role);
    }

    [Fact]
    public async Task ManagerProviderPrompt_UsesManagerScope()
    {
        using var host = new TestHost(providerConfigured: true);

        await host.Service.AskAsync(
            "What is today's revenue?",
            Array.Empty<AiChatMessageDto>(),
            "Manager",
            CancellationToken.None);

        var prompt = host.Provider.LastRequest!.SystemPrompt;
        Assert.Contains("The user's role is: Manager", prompt);
        Assert.Contains("Manager does NOT have access to users/team data, activity logs or company settings", prompt);
        Assert.Contains("Team Management, Activity Trail and Settings are Admin-only", prompt);
        Assert.DoesNotContain("Users summary (Admin only", prompt);
    }

    [Fact]
    public async Task ProviderFailure_FallsBackToDatabaseSnapshotWithNotice()
    {
        using var host = new TestHost(providerConfigured: true);
        host.Provider.Result = AiCompletionResult.Fail(AiFailureKind.RateLimited, 429, "quota exhausted");

        var response = await host.Service.AskAsync(
            "What is today's revenue?",
            Array.Empty<AiChatMessageDto>(),
            "Admin",
            CancellationToken.None);

        Assert.True(response.UsedFallback);
        Assert.Equal(1, host.Provider.CallCount);
        Assert.Contains("2475.00", response.Reply);
        Assert.Contains("rate-limited", response.Notice);
        Assert.Equal("database", response.AnswerSource);
    }
}
