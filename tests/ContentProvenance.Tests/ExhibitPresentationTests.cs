using System.Text.RegularExpressions;
using ContentProvenance.Exhibits;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContentProvenance.Tests;

public sealed class ExhibitPresentationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _application;

    public ExhibitPresentationTests(WebApplicationFactory<Program> application)
    {
        _application = application;
    }

    [Theory]
    [InlineData("image", "fronalpstock.jpg", "foundry-landscape.png", "<img")]
    [InlineData("audio", "spoken-wikipedia.mp3", "speech-reading.wav", "<audio")]
    [InlineData("video", "flower.mp4", "speech-avatar.mp4", "<video")]
    [InlineData("text", "hurricane-season.txt", "foundry-passage.txt", "passage")]
    [InlineData("document", "hurricane-season.docx", "foundry-passage.docx", "Download Word document")]
    public async Task Desk_PresentsBothExhibitsInlineAsync(
        string kind, string humanFile, string generatedFile, string preview)
    {
        DirectoryInfo root = Directory.CreateTempSubdirectory("origin-desk-");
        string human = Path.Combine(root.FullName, ".local", "exhibits", humanFile);
        string generated = Path.Combine(root.FullName, ".local", "generated", generatedFile);
        Directory.CreateDirectory(Path.GetDirectoryName(human)!);
        Directory.CreateDirectory(Path.GetDirectoryName(generated)!);

        try
        {
            await File.WriteAllTextAsync(human, "Human passage for comparison.");
            await File.WriteAllTextAsync(generated, "AI passage for comparison.");
            using WebApplicationFactory<Program> app = _application.WithWebHostBuilder(host =>
                host.ConfigureTestServices(services =>
                    services.Replace(ServiceDescriptor.Singleton(new ExhibitFiles(root.FullName)))));
            using HttpClient client = app.CreateClient();
            string html = await client.GetStringAsync($"/?kind={kind}");

            string left = GetExhibit(html, "human");
            string right = GetExhibit(html, "ai");
            Assert.Contains(preview, left, StringComparison.Ordinal);
            Assert.Contains(preview, right, StringComparison.Ordinal);
            if (kind == "text")
            {
                Assert.Contains("Human passage for comparison.", left, StringComparison.Ordinal);
                Assert.Contains("AI passage for comparison.", right, StringComparison.Ordinal);
            }
            else if (kind == "video")
            {
                Assert.Contains("CC0 1.0", left, StringComparison.Ordinal);
                Assert.Contains("MDN Web Docs", left, StringComparison.Ordinal);
                using HttpResponseMessage video = await client.GetAsync("/?handler=Media&kind=video&origin=human");
                Assert.Equal("video/mp4", video.Content.Headers.ContentType?.MediaType);
            }
            else if (kind == "document")
            {
                Assert.Contains("Copilot did not create the document.", right, StringComparison.Ordinal);
                using HttpResponseMessage download = await client.GetAsync("/?handler=Media&kind=document&origin=ai");
                Assert.Equal(generatedFile, download.Content.Headers.ContentDisposition?.FileName);
            }
        }
        finally
        {
            File.Delete(human);
            File.Delete(generated);
            Directory.Delete(Path.GetDirectoryName(human)!);
            Directory.Delete(Path.GetDirectoryName(generated)!);
            Directory.Delete(Path.Combine(root.FullName, ".local"));
            root.Delete();
        }
    }

    private static string GetExhibit(string html, string origin) =>
        Regex.Match(html, $"""(?s)<section\b[^>]*data-origin="{origin}"[^>]*>(.*?)</section>""").Groups[1].Value;

    [Theory]
    [InlineData("human", "ai")]
    [InlineData("ai", "human")]
    public async Task SingleCheck_AttachesItsPillOnlyToTheCheckedExhibitAsync(string origin, string other)
    {
        DirectoryInfo root = Directory.CreateTempSubdirectory("origin-desk-result-");
        DirectoryInfo exhibits = root.CreateSubdirectory(Path.Combine(".local", "exhibits"));
        DirectoryInfo generated = root.CreateSubdirectory(Path.Combine(".local", "generated"));
        string human = Path.Combine(exhibits.FullName, "hurricane-season.txt");
        string ai = Path.Combine(generated.FullName, "foundry-passage.txt");
        try
        {
            await File.WriteAllTextAsync(human, "Human text.");
            await File.WriteAllTextAsync(ai, "AI text.");
            using WebApplicationFactory<Program> app = _application.WithWebHostBuilder(host =>
                host.ConfigureTestServices(services =>
                    services.Replace(ServiceDescriptor.Singleton(new ExhibitFiles(root.FullName)))));
            using HttpClient client = app.CreateClient();
            string initial = await client.GetStringAsync("/?kind=text");
            string token = Regex.Match(initial, """name="__RequestVerificationToken" type="hidden" value="([^"]+)""")
                .Groups[1].Value;
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["kind"] = "text",
                ["origin"] = origin,
                ["__RequestVerificationToken"] = token
            });
            using HttpResponseMessage response = await client.PostAsync("/?handler=Exhibit", form);
            response.EnsureSuccessStatusCode();
            string html = await response.Content.ReadAsStringAsync();

            Assert.Matches(
                """(?s)class="provenance-result"[^>]*>\s*<h3>Content Provenance Results</h3>\s*<span\b[^>]*class="[^"]*outcome-pill[^"]*"[^>]*>Check unavailable</span>""",
                GetExhibit(html, origin));
            Assert.DoesNotContain("outcome-pill", GetExhibit(html, other), StringComparison.Ordinal);
            Assert.Single(Regex.Matches(html, "Check unavailable"));
        }
        finally
        {
            File.Delete(human);
            File.Delete(ai);
            exhibits.Delete();
            generated.Delete();
            Directory.Delete(Path.Combine(root.FullName, ".local"));
            root.Delete();
        }
    }
}
