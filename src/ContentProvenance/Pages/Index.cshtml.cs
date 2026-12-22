using System.Net;
using System.Text;
using System.Text.Json;
using Azure;
using Azure.Identity;
using ContentProvenance.Detection;
using ContentProvenance.Exhibits;
using ContentProvenance.Generation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Caching.Memory;

namespace ContentProvenance.Pages;

public sealed class IndexModel(
    ExhibitFiles files, ProvenanceDetector detector, ContentGenerator generator,
    IMemoryCache previews, ILogger<IndexModel> logger) : PageModel
{
    private static readonly FileExtensionContentTypeProvider MediaTypes = new();
    private static readonly TimeSpan PreviewLifetime = TimeSpan.FromMinutes(10);

    public Exhibit Exhibit { get; private set; } = ExhibitCatalog.Default;
    public bool CanDetect => Exhibit.Key != "text" && detector.Available;
    public bool CanGenerate => generator.Available(Exhibit.Key);
    public bool HasHumanFile => files.Find(Exhibit, generated: false) is not null;
    public bool HasGeneratedFile => files.Find(Exhibit, generated: true) is not null;
    public bool HasImagePreview => files.ImagePreview() is not null;
    public string? PairUnavailableReason => GetPairUnavailableReason(HasHumanFile, HasGeneratedFile || PreviewId is not null);
    public bool IsPackagedDocument { get; private set; }
    public string GeneratedSource => IsPackagedDocument ? "Microsoft Foundry" : Exhibit.Generator;
    public string? GeneratedLicence { get; private set; }
    public string? Error { get; private set; }
    public DetectionResult? Original { get; private set; }
    public DetectionResult? Published { get; private set; }
    public string? OriginalName { get; private set; }
    public string? PublishedName { get; private set; }
    public DetectionResult? HumanExhibitResult { get; private set; }
    public DetectionResult? AiExhibitResult { get; private set; }
    public Guid? PreviewId { get; private set; }
    public string? GeneratedText { get; private set; }
    public string? HumanText { get; private set; }

    public async Task<IActionResult> OnGetAsync(string? kind, CancellationToken cancellationToken) =>
        await LoadAsync(kind, cancellationToken) ? Page() : NotFound();

    public async Task<IActionResult> OnPostUploadAsync(
        string kind, IFormFile? originalFile, IFormFile? publishedFile, CancellationToken cancellationToken)
    {
        if (!await LoadAsync(kind, cancellationToken))
        {
            return NotFound();
        }

        Error = CheckUpload(originalFile);
        if (Error is null && publishedFile is not null)
        {
            if (CheckUpload(publishedFile) is string publishedError)
            {
                Error = $"Published copy: {publishedError}";
            }
        }

        if (Error is null && originalFile is not null)
        {
            OriginalName = Path.GetFileName(originalFile.FileName);
            Original = await CheckUploadAsync(originalFile, cancellationToken);
            if (publishedFile is not null)
            {
                PublishedName = Path.GetFileName(publishedFile.FileName);
                Published = await CheckUploadAsync(publishedFile, cancellationToken);
            }
        }

        return Page();
    }

    public async Task<IActionResult> OnPostExhibitAsync(
        string kind, string origin, CancellationToken cancellationToken)
    {
        if (!await LoadAsync(kind, cancellationToken) || origin is not ("human" or "ai"))
        {
            return NotFound();
        }

        string? path = files.Find(Exhibit, origin == "ai");
        if (path is null)
        {
            Error = "The app cannot find this exhibit file.";
            return Page();
        }

        DetectionResult result = await CheckExhibitAsync(path, cancellationToken);
        if (origin == "ai")
        {
            AiExhibitResult = result;
        }
        else
        {
            HumanExhibitResult = result;
        }

        return Page();
    }

    public async Task<IActionResult> OnPostPairAsync(
        string kind, Guid? previewId, CancellationToken cancellationToken)
    {
        if (!await LoadAsync(kind, cancellationToken))
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            Error = "The app cannot identify that preview. Generate a new original or check the saved exhibits.";
            return Page();
        }

        GeneratedContent? preview = null;
        if (previewId is Guid id)
        {
            if (!previews.TryGetValue(id, out preview) || preview?.Name != Exhibit.GeneratedFile)
            {
                Error = "The app cannot find that preview. Generate a new original or check the saved exhibits.";
                return Page();
            }

            PreviewId = id;
        }

        string? human = files.Find(Exhibit, generated: false);
        string? generated = files.Find(Exhibit, generated: true);
        Error = GetPairUnavailableReason(human is not null, generated is not null || preview is not null);
        if (Error is not null)
        {
            return Page();
        }

        HumanExhibitResult = await CheckExhibitAsync(human!, cancellationToken);
        AiExhibitResult = preview is null
            ? await CheckExhibitAsync(generated!, cancellationToken)
            : await CheckGeneratedAsync(preview, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostGenerateAsync(string kind, CancellationToken cancellationToken)
    {
        if (!await LoadAsync(kind, cancellationToken))
        {
            return NotFound();
        }

        if (!CanGenerate)
        {
            Error = "This app cannot generate this type of content with its current settings.";
            return Page();
        }

        try
        {
            GeneratedContent content = await generator.GenerateAsync(Exhibit.Key, cancellationToken);
            PreviewId = Guid.NewGuid();
            previews.Set(PreviewId.Value, content, PreviewLifetime);
            if (Exhibit.Key == "text")
            {
                GeneratedText = Encoding.UTF8.GetString(content.Bytes);
            }

            AiExhibitResult = await CheckGeneratedAsync(content, cancellationToken);
        }
        catch (Exception exception) when (IsServiceFailure(exception, cancellationToken))
        {
            logger.LogError(exception, "Generation failed for modality {Modality}.", Exhibit.Key);
            Error = "Azure could not generate the content. Check the app log for details.";
        }

        return Page();
    }

    public IActionResult OnGetPreview(Guid id)
    {
        if (!previews.TryGetValue(id, out GeneratedContent? content) || content is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-store";
        return new FileContentResult(content.Bytes, content.MediaType) { EnableRangeProcessing = true };
    }

    public IActionResult OnGetMedia(string kind, string origin)
    {
        Exhibit? exhibit = ExhibitCatalog.Find(kind);
        if (exhibit is null || origin is not ("human" or "ai"))
        {
            return NotFound();
        }

        string? path = files.Find(exhibit, origin == "ai");
        if (path is null)
        {
            return NotFound();
        }

        MediaTypes.TryGetContentType(path, out string? mediaType);
        if (exhibit.Key == "document")
        {
            return PhysicalFile(path, mediaType ?? "application/octet-stream", Path.GetFileName(path));
        }

        return new PhysicalFileResult(path, mediaType ?? "application/octet-stream") { EnableRangeProcessing = true };
    }

    public IActionResult OnGetImagePlate()
    {
        string? path = files.ImagePreview();
        return path is null ? NotFound() : PhysicalFile(path, "image/jpeg");
    }

    private async Task<bool> LoadAsync(string? kind, CancellationToken cancellationToken)
    {
        Exhibit? exhibit = ExhibitCatalog.Find(kind);
        if (exhibit is null)
        {
            return false;
        }

        Exhibit = exhibit;
        GeneratedLicence = await files.ReadLicenceAsync(exhibit, cancellationToken);
        string? generated = files.Find(exhibit, generated: true);
        IsPackagedDocument = exhibit.Key == "document"
            && Path.GetFileName(generated) == ExhibitFiles.PackagedDocumentName;
        if (exhibit.Key == "text")
        {
            if (files.Find(exhibit, generated: false) is string human)
            {
                HumanText = await System.IO.File.ReadAllTextAsync(human, cancellationToken);
            }

            if (generated is not null)
            {
                GeneratedText = await System.IO.File.ReadAllTextAsync(generated, cancellationToken);
            }
        }

        return true;
    }

    private string? CheckUpload(IFormFile? file) => file is null
        ? "Choose an original file."
        : UploadRules.Check(Exhibit.Accept, file.FileName, file.Length);

    private string? GetPairUnavailableReason(bool hasHuman, bool hasGenerated) => Exhibit.Key switch
    {
        "text" => "Free-form text checks require Microsoft approval and a connected detector.",
        _ when !hasHuman || !hasGenerated => "You need both exhibits to check them together.",
        _ when !CanDetect => "Connect Azure Content Safety and Blob Storage to check both exhibits.",
        _ => null
    };

    private async Task<DetectionResult> CheckUploadAsync(IFormFile file, CancellationToken cancellationToken)
    {
        await using Stream stream = file.OpenReadStream();
        return await CheckAsync(Path.GetExtension(file.FileName).ToLowerInvariant(), stream, cancellationToken);
    }

    private async Task<DetectionResult> CheckExhibitAsync(string path, CancellationToken cancellationToken)
    {
        await using FileStream stream = System.IO.File.OpenRead(path);
        return await CheckAsync(Path.GetExtension(path), stream, cancellationToken);
    }

    private async Task<DetectionResult> CheckGeneratedAsync(GeneratedContent content, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(content.Bytes, writable: false);
        return await CheckAsync(Path.GetExtension(content.Name), stream, cancellationToken);
    }

    private async Task<DetectionResult> CheckAsync(string extension, Stream stream, CancellationToken cancellationToken)
    {
        if (!CanDetect)
        {
            return new DetectionResult(DetectionResult.Unavailable, []);
        }

        try
        {
            return await detector.CheckAsync(extension, stream, cancellationToken);
        }
        catch (RequestFailedException exception) when (exception.Status == (int)HttpStatusCode.TooManyRequests)
        {
            logger.LogWarning(exception, "The Azure detector rate limit was reached for {Modality}.", Exhibit.Key);
            return new DetectionResult(DetectionResult.RateLimited, []);
        }
        catch (Exception exception) when (IsServiceFailure(exception, cancellationToken))
        {
            logger.LogError(exception, "Detection failed for modality {Modality}.", Exhibit.Key);
            return new DetectionResult(DetectionResult.Failed, []);
        }
    }

    private static bool IsServiceFailure(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or RequestFailedException or AuthenticationFailedException or
            CredentialUnavailableException or JsonException or InvalidDataException or TimeoutException
        || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);
}
