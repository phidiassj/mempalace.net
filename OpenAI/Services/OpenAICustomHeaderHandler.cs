using System.Net.Http.Headers;

namespace Mempalace.Net.OpenAI.Services;

internal sealed class OpenAICustomHeaderHandler(
    string apiKey,
    string baseEndpoint,
    string anthropicVersion) : DelegatingHandler
{
    private readonly string _apiKey = apiKey;
    private readonly string _baseEndpoint = baseEndpoint;
    private readonly string _anthropicVersion = anthropicVersion;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (IsAnthropicEndpoint(this._baseEndpoint))
        {
            request.Headers.Authorization = null;
            request.Headers.Remove("x-api-key");
            request.Headers.Remove("anthropic-version");
            request.Headers.Add("x-api-key", this._apiKey);
            request.Headers.Add("anthropic-version", this._anthropicVersion);

            if (request.Content is not null)
            {
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            }
        }
        else
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", this._apiKey);
        }

        return base.SendAsync(request, cancellationToken);
    }

    private static bool IsAnthropicEndpoint(string? baseEndpoint)
    {
        if (string.IsNullOrWhiteSpace(baseEndpoint))
        {
            return false;
        }

        return Uri.TryCreate(baseEndpoint, UriKind.Absolute, out var uri) &&
               uri.Host.Contains("anthropic.com", StringComparison.OrdinalIgnoreCase);
    }
}
