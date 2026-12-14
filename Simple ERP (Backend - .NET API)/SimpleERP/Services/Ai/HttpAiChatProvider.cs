using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace SimpleERP.Services.Ai
{
    /// <summary>
    /// Single HTTP provider that speaks either the Google Gemini REST API or any
    /// OpenAI-compatible /chat/completions endpoint, selected by configuration.
    /// All provider failures are returned as data (never thrown) so the assistant
    /// can fall back to a database-backed answer.
    /// </summary>
    public class HttpAiChatProvider : IAiChatProvider
    {
        // Free tiers retire model ids without notice (Groq keeps removing Llama builds).
        // When the configured model is gone, one supported chat model is discovered and
        // reused for the lifetime of the process.
        private static volatile string? _recoveredModel;

        private readonly HttpClient _http;
        private readonly AiSettings _settings;
        private readonly ILogger<HttpAiChatProvider> _logger;

        public HttpAiChatProvider(HttpClient http, AiSettings settings, ILogger<HttpAiChatProvider> logger)
        {
            _http = http;
            _settings = settings;
            _logger = logger;
        }

        private string CurrentModel => _recoveredModel ?? _settings.Model;

        public string ProviderName => _settings.IsGemini ? "Gemini" : "OpenAI-compatible";

        public string ModelName => CurrentModel;

        public bool IsConfigured => _settings.IsConfigured;

        public async Task<AiCompletionResult> CompleteAsync(AiCompletionRequest request, CancellationToken cancellationToken)
        {
            if (!IsConfigured)
                return AiCompletionResult.Fail(AiFailureKind.NotConfigured, null, "No AI provider API key is configured.");

            if (!Uri.TryCreate(_settings.ResolvedBaseUrl, UriKind.Absolute, out _))
            {
                _logger.LogError("Ai:BaseUrl '{BaseUrl}' is not a valid absolute URL", _settings.ResolvedBaseUrl);
                return AiCompletionResult.Fail(AiFailureKind.NotConfigured, null, "Ai:BaseUrl is not a valid URL.");
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_settings.TimeoutSeconds, 5, 120)));

            try
            {
                var response = _settings.IsGemini
                    ? await SendGeminiAsync(request, timeoutCts.Token)
                    : await SendOpenAiCompatibleAsync(request, false, null, timeoutCts.Token);

                if (!_settings.IsGemini && response.StatusCode == HttpStatusCode.NotFound)
                {
                    // The model id is retired or misspelled: look one up and retry once.
                    var rejectedBody = await response.Content.ReadAsStringAsync(timeoutCts.Token);
                    response.Dispose();

                    var replacement = await TryResolveModelAsync(timeoutCts.Token);
                    if (replacement is null)
                    {
                        _logger.LogWarning(
                            "AI model '{Model}' was rejected (404) and no replacement was found: {Body}",
                            CurrentModel,
                            Truncate(rejectedBody));
                        return AiCompletionResult.Fail(AiFailureKind.Transient, 404, Truncate(rejectedBody));
                    }

                    _logger.LogWarning(
                        "AI model '{Model}' is unavailable; retrying with '{Replacement}'",
                        CurrentModel,
                        replacement);
                    _recoveredModel = replacement;

                    response = await SendOpenAiCompatibleAsync(request, false, null, timeoutCts.Token);
                }

                using (response)
                {
                    var outcome = await ReadResponseAsync(response, _settings.IsGemini, timeoutCts.Token);

                    // Reasoning models (gpt-oss and friends) can spend the whole budget
                    // on internal reasoning and return an empty message. Ask once more
                    // with light reasoning and a bigger allowance.
                    if (outcome.ReasoningOnly && !_settings.IsGemini)
                    {
                        _logger.LogInformation(
                            "AI model '{Model}' returned reasoning only; retrying with low reasoning effort",
                            CurrentModel);

                        using var retry = await SendOpenAiCompatibleAsync(
                            request,
                            lowReasoning: true,
                            maxTokensOverride: Math.Clamp(request.MaxTokens * 2, 128, 2048),
                            timeoutCts.Token);

                        outcome = await ReadResponseAsync(retry, false, timeoutCts.Token);
                    }

                    return outcome.Result;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The caller went away: let the request pipeline handle it.
                throw;
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("AI provider timed out after {Seconds}s", _settings.TimeoutSeconds);
                return AiCompletionResult.Fail(AiFailureKind.Timeout, null, "The AI provider timed out.");
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "AI provider request failed");
                return AiCompletionResult.Fail(AiFailureKind.Transient, null, "The AI provider is unreachable.");
            }
            catch (Exception ex)
            {
                // Never surface provider/configuration problems as a 503: the assistant
                // still answers from the database instead of failing the whole request.
                _logger.LogError(ex, "AI provider call failed unexpectedly");
                return AiCompletionResult.Fail(AiFailureKind.Transient, null, ex.Message);
            }
        }

        private Task<HttpResponseMessage> SendGeminiAsync(AiCompletionRequest request, CancellationToken cancellationToken)
        {
            var url = $"{_settings.ResolvedBaseUrl}/models/{Uri.EscapeDataString(_settings.Model)}:generateContent" +
                      $"?key={Uri.EscapeDataString(_settings.ApiKey!)}";

            var body = new
            {
                system_instruction = new
                {
                    parts = new[] { new { text = request.SystemPrompt } }
                },
                contents = request.Messages.Select(m => new
                {
                    role = m.Role.Equals("assistant", StringComparison.OrdinalIgnoreCase) ? "model" : "user",
                    parts = new[] { new { text = m.Content } }
                }),
                generationConfig = new
                {
                    maxOutputTokens = request.MaxTokens,
                    temperature = 0.4,
                    topP = 0.9
                }
            };

            return _http.PostAsJsonAsync(url, body, cancellationToken);
        }

        private Task<HttpResponseMessage> SendOpenAiCompatibleAsync(
            AiCompletionRequest request,
            bool lowReasoning,
            int? maxTokensOverride,
            CancellationToken cancellationToken)
        {
            var url = $"{_settings.ResolvedBaseUrl}/chat/completions";

            var messages = new List<object>(request.Messages.Count + 1)
            {
                new { role = "system", content = request.SystemPrompt }
            };

            messages.AddRange(request.Messages.Select(m => (object)new
            {
                role = m.Role.Equals("assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" : "user",
                content = m.Content
            }));

            var body = new Dictionary<string, object?>
            {
                ["model"] = CurrentModel,
                ["messages"] = messages,
                ["max_tokens"] = maxTokensOverride ?? request.MaxTokens,
                ["temperature"] = 0.4
            };

            if (lowReasoning)
                body["reasoning_effort"] = "low";

            var httpRequest = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(body)
            };
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);

            return _http.SendAsync(httpRequest, cancellationToken);
        }

        /// <summary>
        /// Asks the OpenAI-compatible provider which models it serves and picks a chat
        /// model, preferring current small/fast free-tier ids over retired ones.
        /// </summary>
        private async Task<string?> TryResolveModelAsync(CancellationToken cancellationToken)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, $"{_settings.ResolvedBaseUrl}/models");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);

                using var response = await _http.SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode) return null;

                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                if (!document.RootElement.TryGetProperty("data", out var data) ||
                    data.ValueKind != JsonValueKind.Array)
                {
                    return null;
                }

                var ids = data.EnumerateArray()
                    .Where(item => item.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetProperty("id").GetString())
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Select(id => id!)
                    .ToList();

                if (ids.Count == 0) return null;

                // Preference order: capable free-tier chat models first.
                var preferred = new[]
                {
                    "openai/gpt-oss-20b",
                    "openai/gpt-oss-120b",
                    "llama-3.1-8b-instant",
                    "meta-llama/llama-4-scout-17b-16e-instruct",
                    "meta-llama/llama-4-maverick-17b-128e-instruct",
                    "qwen/qwen3-32b",
                    "gemma2-9b-it",
                    "llama-3.3-70b-versatile",
                    "mixtral-8x7b-32768"
                };

                foreach (var candidate in preferred)
                {
                    var match = ids.FirstOrDefault(id => id.Equals(candidate, StringComparison.OrdinalIgnoreCase));
                    if (match is not null) return match;
                }

                // Anything that is not an audio, moderation or embedding model.
                return ids.FirstOrDefault(id =>
                    !id.Contains("whisper", StringComparison.OrdinalIgnoreCase) &&
                    !id.Contains("tts", StringComparison.OrdinalIgnoreCase) &&
                    !id.Contains("guard", StringComparison.OrdinalIgnoreCase) &&
                    !id.Contains("embed", StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not list AI provider models");
                return null;
            }
        }

        private readonly record struct ReadOutcome(AiCompletionResult Result, bool ReasoningOnly);

        private async Task<ReadOutcome> ReadResponseAsync(
            HttpResponseMessage response,
            bool isGemini,
            CancellationToken cancellationToken)
        {
            var status = (int)response.StatusCode;
            var payload = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return Fail(AiCompletionResult.Fail(AiFailureKind.RateLimited, status, "The AI provider rate limit was reached."));

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                _logger.LogWarning("AI provider rejected the API key (status {Status})", status);
                return Fail(AiCompletionResult.Fail(AiFailureKind.Unauthorized, status, "The AI provider rejected the API key."));
            }

            if (status >= 500)
                return Fail(AiCompletionResult.Fail(AiFailureKind.Transient, status, "The AI provider is temporarily unavailable."));

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("AI provider returned status {Status}: {Body}", status, Truncate(payload));
                return Fail(AiCompletionResult.Fail(
                    AiFailureKind.Transient,
                    status,
                    $"The AI provider rejected the request ({status}). {Truncate(payload)}".Trim()));
            }

            try
            {
                using var document = JsonDocument.Parse(payload);
                var root = document.RootElement;

                var text = isGemini ? ReadGeminiText(root) : ReadOpenAiText(root);

                if (!string.IsNullOrWhiteSpace(text))
                    return new ReadOutcome(AiCompletionResult.Success(text.Trim()), false);

                var reasoningOnly = !isGemini && HasReasoningOnly(root);

                return new ReadOutcome(
                    AiCompletionResult.Fail(
                        AiFailureKind.InvalidResponse,
                        status,
                        $"The AI provider returned an empty answer. {Truncate(payload)}".Trim()),
                    reasoningOnly);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Could not parse the AI provider response");
                return Fail(AiCompletionResult.Fail(
                    AiFailureKind.InvalidResponse,
                    status,
                    $"Unreadable AI provider response. {Truncate(payload)}".Trim()));
            }
        }

        private static ReadOutcome Fail(AiCompletionResult result) => new(result, false);

        private static bool HasReasoningOnly(JsonElement root)
        {
            if (!root.TryGetProperty("choices", out var choices) ||
                choices.ValueKind != JsonValueKind.Array ||
                choices.GetArrayLength() == 0)
            {
                return false;
            }

            if (!choices[0].TryGetProperty("message", out var message)) return false;

            var hasReasoning =
                (message.TryGetProperty("reasoning", out var reasoning) &&
                 reasoning.ValueKind == JsonValueKind.String &&
                 !string.IsNullOrWhiteSpace(reasoning.GetString())) ||
                (message.TryGetProperty("reasoning_content", out var reasoningContent) &&
                 reasoningContent.ValueKind == JsonValueKind.String &&
                 !string.IsNullOrWhiteSpace(reasoningContent.GetString()));

            return hasReasoning;
        }

        private static string Truncate(string? value, int max = 280)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var single = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
            return single.Length <= max ? single : single[..max] + "…";
        }

        private static string? ReadGeminiText(JsonElement root)
        {
            if (!root.TryGetProperty("candidates", out var candidates) ||
                candidates.ValueKind != JsonValueKind.Array ||
                candidates.GetArrayLength() == 0)
            {
                return null;
            }

            var candidate = candidates[0];

            if (!candidate.TryGetProperty("content", out var content) ||
                !content.TryGetProperty("parts", out var parts) ||
                parts.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var chunks = new List<string>();
            foreach (var part in parts.EnumerateArray())
            {
                if (part.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
                    chunks.Add(text.GetString() ?? string.Empty);
            }

            return string.Join(Environment.NewLine, chunks.Where(c => !string.IsNullOrWhiteSpace(c)));
        }

        private static string? ReadOpenAiText(JsonElement root)
        {
            if (!root.TryGetProperty("choices", out var choices) ||
                choices.ValueKind != JsonValueKind.Array ||
                choices.GetArrayLength() == 0)
            {
                return null;
            }

            return choices[0].TryGetProperty("message", out var message) &&
                   message.TryGetProperty("content", out var content) &&
                   content.ValueKind == JsonValueKind.String
                ? content.GetString()
                : null;
        }
    }
}
