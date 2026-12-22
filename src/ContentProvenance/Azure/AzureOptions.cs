namespace ContentProvenance.Azure;

public sealed class AzureOptions
{
    public const string Section = "Provenance";

    public Uri? DetectorEndpoint { get; init; }
    public Uri? BlobEndpoint { get; init; }
    public string Container { get; init; } = "provenance-input";
    public Uri? OpenAiEndpoint { get; init; }
    public string? ImageDeployment { get; init; }
    public string? TextDeployment { get; init; }
    public string? SpeechResourceId { get; init; }
    public Uri? SpeechEndpoint { get; init; }

    public bool UsesHttps() =>
        new[] { DetectorEndpoint, BlobEndpoint, OpenAiEndpoint, SpeechEndpoint }
            .All(endpoint => endpoint is null || (endpoint.IsAbsoluteUri && endpoint.Scheme == Uri.UriSchemeHttps));
}
