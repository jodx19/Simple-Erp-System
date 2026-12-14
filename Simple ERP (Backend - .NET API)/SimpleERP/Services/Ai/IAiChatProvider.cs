namespace SimpleERP.Services.Ai
{
    public sealed record AiChatTurn(string Role, string Content);

    public sealed record AiCompletionRequest(string SystemPrompt, IReadOnlyList<AiChatTurn> Messages, int MaxTokens);

    public enum AiFailureKind
    {
        None,
        NotConfigured,
        RateLimited,
        Unauthorized,
        Timeout,
        Transient,
        InvalidResponse
    }

    public sealed record AiCompletionResult(string? Content, AiFailureKind Failure, int? StatusCode, string? Error)
    {
        public bool Succeeded => Failure == AiFailureKind.None && !string.IsNullOrWhiteSpace(Content);

        public static AiCompletionResult Success(string content) =>
            new(content, AiFailureKind.None, 200, null);

        public static AiCompletionResult Fail(AiFailureKind kind, int? statusCode, string? error) =>
            new(null, kind, statusCode, error);
    }

    public interface IAiChatProvider
    {
        string ProviderName { get; }

        string ModelName { get; }

        bool IsConfigured { get; }

        Task<AiCompletionResult> CompleteAsync(AiCompletionRequest request, CancellationToken cancellationToken);
    }
}
