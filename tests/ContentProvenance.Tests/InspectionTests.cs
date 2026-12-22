using System.Text.RegularExpressions;
using ContentProvenance.Exhibits;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContentProvenance.Tests;

public sealed partial class InspectionTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly WebApplicationFactory<Program> _application;
    private readonly HttpClient _client;

    public InspectionTests(WebApplicationFactory<Program> application)
    {
        _application = application.WithWebHostBuilder(host => host.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton(new ExhibitFiles(AppContext.BaseDirectory)))));
        _client = _application.CreateClient();
    }

    [Fact]
    public async Task CheckPair_ReportsMissingExhibitWithoutInventingAResultAsync()
    {
        string token = await GetTokenAsync("image", CancellationToken.None);
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["kind"] = "image",
            ["__RequestVerificationToken"] = token
        });
        using HttpResponseMessage response = await _client.PostAsync("/?handler=Pair", form);
        string result = await response.Content.ReadAsStringAsync();

        Assert.Contains("You need both exhibits to check them together.", result, StringComparison.Ordinal);
        Assert.DoesNotContain("No supported AI provenance signals detected", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckPair_ExpiredGeneratedPreviewDoesNotCheckTheSavedPairInsteadAsync()
    {
        string token = await GetTokenAsync("image", CancellationToken.None);
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["kind"] = "image",
            ["previewId"] = Guid.NewGuid().ToString(),
            ["__RequestVerificationToken"] = token
        });
        using HttpResponseMessage response = await _client.PostAsync("/?handler=Pair", form);
        string result = await response.Content.ReadAsStringAsync();

        Assert.Contains("The app cannot find that preview.", result, StringComparison.Ordinal);
        Assert.DoesNotContain("No supported AI provenance signals detected", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Upload_ForDifferentModality_ReportsInvalidFileAsync()
    {
        string token = await GetTokenAsync("image", CancellationToken.None);
        using var form = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" },
            { new StringContent("image"), "kind" },
            { new ByteArrayContent([0, 1, 2]), "originalFile", "recording.wav" }
        };
        using HttpResponseMessage response = await _client.PostAsync("/?handler=Upload", form);
        string result = await response.Content.ReadAsStringAsync();

        Assert.Contains("Choose a supported file format for this content type.", result, StringComparison.Ordinal);
        Assert.DoesNotContain("No supported AI provenance signals detected", result, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        _client.Dispose();
        _application.Dispose();
    }

    private async Task<string> GetTokenAsync(string kind, CancellationToken cancellationToken)
    {
        string html = await _client.GetStringAsync($"/?kind={kind}", cancellationToken);
        return FormToken().Match(html).Groups[1].Value;
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex FormToken();
}
