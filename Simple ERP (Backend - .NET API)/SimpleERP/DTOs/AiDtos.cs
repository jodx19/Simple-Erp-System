using System.ComponentModel.DataAnnotations;

namespace SimpleERP.DTOs
{
    public class AiChatMessageDto
    {
        /// <summary>"user" or "assistant".</summary>
        public string Role { get; set; } = "user";

        public string Content { get; set; } = string.Empty;
    }

    public class AiChatRequestDto
    {
        [Required(ErrorMessage = "A message is required.")]
        [StringLength(2000, MinimumLength = 2)]
        public string Message { get; set; } = string.Empty;

        public List<AiChatMessageDto>? History { get; set; }
    }

    public class AiChatResponseDto
    {
        public string Reply { get; set; } = string.Empty;

        /// <summary>True when the answer came from the local DB-backed rules, not the LLM.</summary>
        public bool UsedFallback { get; set; }

        /// <summary>
        /// Which grounding produced this answer: "ai" for a live model reply,
        /// "database" for a rule-based answer computed from the ERP snapshot, or
        /// "role-guide" for documented how-to/workflow guidance.
        /// </summary>
        public string AnswerSource { get; set; } = "ai";

        public string Provider { get; set; } = "local";

        public string Model { get; set; } = "rule-based";

        public string? Notice { get; set; }

        public IReadOnlyList<string> Suggestions { get; set; } = Array.Empty<string>();
    }

    /// <summary>Admin-only view of the live AI wiring, including a real probe call.</summary>
    public class AiDiagnosticsDto
    {
        public string Provider { get; set; } = string.Empty;
        public string Model { get; set; } = string.Empty;
        public string BaseUrl { get; set; } = string.Empty;
        public bool ApiKeyConfigured { get; set; }
        public int TimeoutSeconds { get; set; }
        public int MaxTokens { get; set; }
        public bool ProbeSucceeded { get; set; }
        public string? ProbeFailure { get; set; }
        public int? ProbeStatusCode { get; set; }
        public string? ProbeError { get; set; }
        public long ProbeLatencyMs { get; set; }
    }
}
