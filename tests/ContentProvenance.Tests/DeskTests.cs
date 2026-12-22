using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ContentProvenance.Tests;

public sealed class DeskTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public DeskTests(WebApplicationFactory<Program> application)
    {
        _client = application.CreateClient();
    }

    [Theory]
    [InlineData("image")]
    [InlineData("text")]
    [InlineData("audio")]
    [InlineData("video")]
    [InlineData("document")]
    public async Task Desk_OffersSeparateSourcesAndDetectorResultsAsync(string kind)
    {
        string html = await _client.GetStringAsync($"/?kind={kind}", TestContextToken);

        Assert.Contains("Human-created", html, StringComparison.Ordinal);
        Assert.Contains("AI-generated", html, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"evidence\"", html, StringComparison.Ordinal);
        Assert.Contains("Check both exhibits", html, StringComparison.Ordinal);
        Assert.Matches("""<dialog\b[^>]*id="check-progress"[^>]*aria-labelledby="check-progress-title"[^>]*>""", html);
        Assert.Contains($"""data-modality="{kind}" """.TrimEnd(), html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("image", "signed C2PA manifest", "You cannot tell whether an image has a supported signal from its file extension")]
    [InlineData("audio", "embedded audio watermark", "Signals vary by voice, file format and how you generate the audio.")]
    [InlineData("video", "C2PA Content Credentials", "An avatar or animation is not a provenance signal.")]
    [InlineData("document", "Office AI declaration", "A file check cannot verify a free-form text watermark")]
    public async Task Desk_ExplainsWhatMakesAFileDetectableAsync(string kind, string evidence, string limitation)
    {
        string html = await _client.GetStringAsync($"/?kind={kind}", TestContextToken);

        Assert.Contains("When detection is possible", html, StringComparison.Ordinal);
        Assert.Contains(evidence, html, StringComparison.Ordinal);
        Assert.Contains(limitation, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TextDesk_ExplainsAccessRequirementAsync()
    {
        string html = await _client.GetStringAsync("/?kind=text", TestContextToken);

        Assert.Contains("Microsoft approval", html, StringComparison.Ordinal);
        Assert.Contains("mailto:provenance-api-access@microsoft.com", html, StringComparison.Ordinal);
        Assert.Contains("Azure subscription ID", html, StringComparison.Ordinal);
        Assert.Contains("API endpoint and authentication instructions", html, StringComparison.Ordinal);
        Assert.Contains("RequestControlled", html, StringComparison.Ordinal);
        Assert.Contains("x-ms-oai-enable-text-watermark: true", html, StringComparison.Ordinal);
        Assert.Contains("A watermark request does not confirm that the model added one.", html, StringComparison.Ordinal);
        Assert.Contains("AlwaysEnabled", html, StringComparison.Ordinal);
        Assert.Contains("Disabled", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Check your files", html, StringComparison.Ordinal);
        Assert.Matches("""<button\b[^>]*disabled[^>]*aria-describedby="pair-unavailable"[^>]*>\s*Check both exhibits""", html);
        Assert.DoesNotContain("No supported AI provenance signals detected", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnrecognisedModality_ReturnsNotFoundAsync()
    {
        using HttpResponseMessage response = await _client.GetAsync("/?kind=other", TestContextToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static CancellationToken TestContextToken => CancellationToken.None;
}
