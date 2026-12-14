using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace SimpleERP.Services.Ai
{
    /// <summary>
    /// Read from the "Ai" configuration section (appsettings / environment variables).
    /// Never commit the API key: use Ai__ApiKey, the hosting panel or user-secrets.
    /// Parsing is deliberately tolerant: a malformed or empty value must never take
    /// the whole assistant down, it only falls back to sane defaults.
    /// </summary>
    public class AiSettings
    {
        public const string SectionName = "Ai";

        // "Gemini" (Google AI Studio) or anything else (OpenAI-compatible /chat/completions,
        // e.g. Groq, OpenRouter, Together, local LLM).
        public string Provider { get; set; } = "Gemini";

        // Optional override; sensible defaults are applied per provider.
        public string? BaseUrl { get; set; }

        public string Model { get; set; } = "gemini-2.5-flash";

        public string? ApiKey { get; set; }

        public int TimeoutSeconds { get; set; } = 20;

        public int MaxTokens { get; set; } = 512;

        public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);

        public bool IsGemini => Provider.Equals("Gemini", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Base address with the usual copy/paste mistakes corrected: missing scheme,
        /// markdown link wrappers, quotes, trailing slash, or a full endpoint pasted
        /// instead of the API root.
        /// </summary>
        public string ResolvedBaseUrl
        {
            get
            {
                var raw = (BaseUrl ?? string.Empty).Trim();

                if (raw.Length == 0)
                {
                    raw = IsGemini
                        ? "https://generativelanguage.googleapis.com/v1beta"
                        : "https://api.openai.com/v1";
                }
                else
                {
                    // Pull the first real URL out of the value; hosting panels often end up
                    // with "[https://host/v1](https://host/v1)" or quoted/pasted text.
                    var match = System.Text.RegularExpressions.Regex.Match(
                        raw,
                        @"https?://[^\s\)\]\}<>""']+",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                    if (match.Success)
                    {
                        raw = match.Value.TrimEnd('.', ',', ';', ':');
                    }
                    else if (!raw.Contains("://", StringComparison.Ordinal))
                    {
                        raw = "https://" + raw.Trim('/');
                    }
                }

                if (IsGemini)
                {
                    raw = raw.Replace("/models", string.Empty, StringComparison.OrdinalIgnoreCase);
                }
                else
                {
                    raw = raw.Replace("/chat/completions", string.Empty, StringComparison.OrdinalIgnoreCase);
                }

                return raw.TrimEnd('/');
            }
        }

        public static AiSettings FromConfiguration(IConfiguration configuration)
        {
            var section = configuration.GetSection(SectionName);

            var provider = Clean(section["Provider"]) ?? "Gemini";
            var isGemini = provider.Equals("Gemini", StringComparison.OrdinalIgnoreCase);

            return new AiSettings
            {
                Provider = provider,
                BaseUrl = Clean(section["BaseUrl"]),
                Model = Clean(section["Model"]) ?? (isGemini ? "gemini-2.5-flash" : "gpt-4o-mini"),
                ApiKey = Clean(section["ApiKey"]),
                TimeoutSeconds = ParseInt(section["TimeoutSeconds"], 20, 5, 120),
                MaxTokens = ParseInt(section["MaxTokens"], 512, 128, 2048)
            };
        }

        private static string? Clean(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;

            // Strip invisible characters and wrapping quotes from copy/pasted values.
            var cleaned = value
                .Replace("\u200B", string.Empty, StringComparison.Ordinal)
                .Replace("\uFEFF", string.Empty, StringComparison.Ordinal)
                .Trim()
                .Trim('"', '\'', '`')
                .Trim();

            return cleaned.Length == 0 ? null : cleaned;
        }

        private static int ParseInt(string? value, int fallback, int min, int max) =>
            int.TryParse(value?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                ? Math.Clamp(parsed, min, max)
                : fallback;
    }
}
