using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SimpleERP.DTOs;
using SimpleERP.Services.Ai;

namespace SimpleERP.Controllers
{
    [Authorize]
    public class AiController : BaseApiController
    {
        private readonly IAiAssistantService _assistant;
        private readonly IAiChatProvider _provider;
        private readonly AiSettings _settings;
        private readonly ILogger<AiController> _logger;

        public AiController(
            IAiAssistantService assistant,
            IAiChatProvider provider,
            AiSettings settings,
            ILogger<AiController> logger)
        {
            _assistant = assistant;
            _provider = provider;
            _settings = settings;
            _logger = logger;
        }

        [HttpPost("chat")]
        [ProducesResponseType(typeof(AiChatResponseDto), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
        public async Task<ActionResult<AiChatResponseDto>> Chat(
            [FromBody] AiChatRequestDto request,
            CancellationToken cancellationToken)
        {
            var role = User.IsInRole("Admin") ? "Admin"
                : User.IsInRole("Manager") ? "Manager"
                : "Employee";

            try
            {
                var response = await _assistant.AskAsync(
                    request.Message.Trim(),
                    request.History ?? new List<AiChatMessageDto>(),
                    role,
                    cancellationToken);

                return Ok(response);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The browser closed the request; nothing useful to return.
                return StatusCode(StatusCodes.Status499ClientClosedRequest);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AI assistant request failed");
                return Problem(
                    title: "AI assistant unavailable",
                    detail: "The assistant could not answer right now. Please try again in a moment.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        }
        /// <summary>
        /// Admin-only wiring check: shows the effective provider/model/base URL and
        /// makes one small real call so a bad key or URL is obvious immediately.
        /// </summary>
        [HttpGet("diagnostics")]
        [Authorize(Roles = "Admin")]
        [ProducesResponseType(typeof(AiDiagnosticsDto), StatusCodes.Status200OK)]
        public async Task<ActionResult<AiDiagnosticsDto>> Diagnostics(CancellationToken cancellationToken)
        {
            var diagnostics = new AiDiagnosticsDto
            {
                Provider = _provider.ProviderName,
                Model = _provider.ModelName,
                BaseUrl = _settings.ResolvedBaseUrl,
                ApiKeyConfigured = _settings.IsConfigured,
                TimeoutSeconds = _settings.TimeoutSeconds,
                MaxTokens = _settings.MaxTokens
            };

            if (!_settings.IsConfigured)
            {
                diagnostics.ProbeFailure = AiFailureKind.NotConfigured.ToString();
                diagnostics.ProbeError = "No API key is configured.";
                return Ok(diagnostics);
            }

            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var result = await _provider.CompleteAsync(
                new AiCompletionRequest(
                    "You are a connectivity probe. Reply with the single word: OK.",
                    new[] { new AiChatTurn("user", "ping") },
                    128),
                cancellationToken);
            stopwatch.Stop();

            diagnostics.ProbeSucceeded = result.Succeeded;
            diagnostics.ProbeFailure = result.Failure.ToString();
            diagnostics.ProbeStatusCode = result.StatusCode;
            diagnostics.ProbeError = result.Error ?? result.Content;
            diagnostics.ProbeLatencyMs = stopwatch.ElapsedMilliseconds;

            return Ok(diagnostics);
        }
    }
}
