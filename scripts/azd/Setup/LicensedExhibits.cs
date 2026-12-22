using System.Net.Http.Json;
using AngleSharp.Html.Parser;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Setup;

internal static class LicensedExhibits
{
    private const string Photograph = "https://upload.wikimedia.org/wikipedia/commons/3/3f/Fronalpstock_big.jpg";
    private const string Preview = "https://upload.wikimedia.org/wikipedia/commons/thumb/3/3f/Fronalpstock_big.jpg/960px-Fronalpstock_big.jpg";
    private const string Recording = "https://upload.wikimedia.org/wikipedia/commons/transcoded/5/5f/En-1878_North_Lancashire_by-election-article.ogg/En-1878_North_Lancashire_by-election-article.ogg.mp3";
    private const string FlowerClip = "https://raw.githubusercontent.com/mdn/interactive-examples/9991b045e1561681d3ffc66215b92f68531ec97b/live-examples/media/cc0-videos/flower.mp4";
    private const string Article = "https://en.wikipedia.org/w/api.php?action=parse&oldid=218080365&section=0&prop=text&formatversion=2&format=json";
    private const string Credit = "Wikipedia contributors / 2005 Atlantic hurricane season (revision 218080365) / CC BY-SA 4.0";
    private const long MaximumFileBytes = 100_000_000;

    public static async Task PrepareAsync(HttpClient client, CancellationToken cancellationToken)
    {
        string directory = Path.GetFullPath("src/ContentProvenance/.local/exhibits");
        Directory.CreateDirectory(directory);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OriginDesk/1.0 (Creative Commons exhibit preparation)");

        await Task.WhenAll(
            DownloadAsync(client, Photograph, Path.Combine(directory, "fronalpstock.jpg"), cancellationToken),
            DownloadAsync(client, Preview, Path.Combine(directory, "fronalpstock-preview.jpg"), cancellationToken),
            DownloadAsync(client, Recording, Path.Combine(directory, "spoken-wikipedia.mp3"), cancellationToken),
            DownloadAsync(client, FlowerClip, Path.Combine(directory, "flower.mp4"), cancellationToken),
            PrepareArticleAsync(client, directory, cancellationToken));
        await PrepareFoundryDocumentAsync(Path.GetDirectoryName(directory)!, cancellationToken);
        Console.WriteLine("Prepared the five human-created exhibits.");
    }

    private static async Task DownloadAsync(
        HttpClient client, string address, string path, CancellationToken cancellationToken)
    {
        if (File.Exists(path))
        {
            return;
        }

        using HttpResponseMessage response = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();
        await using Stream input = await response.Content.ReadAsStreamAsync(cancellationToken);
        await WriteAsync(input, path, cancellationToken);
    }

    private static async Task PrepareArticleAsync(HttpClient client, string directory, CancellationToken cancellationToken)
    {
        string textPath = Path.Combine(directory, "hurricane-season.txt");
        string documentPath = Path.Combine(directory, "hurricane-season.docx");
        if (File.Exists(textPath) && File.Exists(documentPath))
        {
            return;
        }

        ArticleResponse response = await client.GetFromJsonAsync<ArticleResponse>(Article, cancellationToken)
            ?? throw new InvalidDataException("Wikipedia did not return the requested article revision.");
        var parser = new HtmlParser();
        AngleSharp.Html.Dom.IHtmlDocument html = await parser.ParseDocumentAsync(response.Parse.Text, cancellationToken);
        string[] paragraphs = html.QuerySelectorAll(".mw-parser-output > p")
            .Select(paragraph => paragraph.TextContent.Trim())
            .Where(paragraph => paragraph.Length > 0)
            .ToArray();
        if (paragraphs.Length == 0)
        {
            throw new InvalidDataException("The setup tool could not find the introduction in the Wikipedia revision.");
        }

        await File.WriteAllTextAsync(textPath, string.Join("\n\n", paragraphs), cancellationToken);
        SaveDocument(documentPath, "2005 Atlantic hurricane season", paragraphs, Credit,
            "https://creativecommons.org/licenses/by-sa/4.0/");
    }

    private static async Task PrepareFoundryDocumentAsync(string directory, CancellationToken cancellationToken)
    {
        string generated = Path.Combine(directory, "generated");
        string textPath = Path.Combine(generated, "foundry-passage.txt");
        string documentPath = Path.Combine(generated, "foundry-passage.docx");
        if (!File.Exists(textPath) || File.Exists(documentPath))
        {
            return;
        }

        string passage = await File.ReadAllTextAsync(textPath, cancellationToken);
        if (string.IsNullOrWhiteSpace(passage))
        {
            throw new InvalidDataException("The saved Foundry passage is empty.");
        }

        string[] paragraphs = passage.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
        SaveDocument(documentPath, "A fictional alpine lake", paragraphs,
            "Text generated by Microsoft Foundry and packaged locally as Word.", "Not a Copilot-created document.");
        Console.WriteLine("Created a Word document from the saved Foundry passage.");
    }

    private static void SaveDocument(string path, string title, string[] paragraphs, string credit, string note)
    {
        using var document = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
        MainDocumentPart part = document.AddMainDocumentPart();
        var body = new Body();
        body.Append(new Paragraph(new Run(new Text(title))));
        foreach (string paragraph in paragraphs)
        {
            body.Append(new Paragraph(new Run(new Text(paragraph))));
        }

        body.Append(new Paragraph(new Run(new Text(credit))));
        body.Append(new Paragraph(new Run(new Text(note))));
        part.Document = new Document(body);
    }

    private static async Task WriteAsync(Stream input, string path, CancellationToken cancellationToken)
    {
        string temporary = $"{path}.{Guid.NewGuid():N}.part";
        try
        {
            await using (FileStream output = File.Create(temporary))
            {
                byte[] buffer = new byte[65_536];
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    if (output.Length + read > MaximumFileBytes)
                    {
                        throw new InvalidDataException("The exhibit file is larger than 100 MB.");
                    }

                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
            }

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private sealed record ArticleResponse(ArticleContent Parse);
    private sealed record ArticleContent(string Text);
}
