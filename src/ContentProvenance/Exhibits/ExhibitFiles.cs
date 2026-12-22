namespace ContentProvenance.Exhibits;

public sealed class ExhibitFiles
{
    public const string PackagedDocumentName = "foundry-passage.docx";

    private readonly string _root;
    private readonly string _localGenerated;

    public ExhibitFiles(IWebHostEnvironment environment) : this(environment.ContentRootPath)
    {
    }

    internal ExhibitFiles(string contentRoot)
    {
        _root = Path.Combine(contentRoot, ".local", "exhibits");
        _localGenerated = Path.Combine(contentRoot, ".local", "generated");
    }

    public string? ImagePreview()
    {
        string path = Path.Combine(_root, "fronalpstock-preview.jpg");
        return File.Exists(path) ? path : Find(ExhibitCatalog.Default, generated: false);
    }

    public string? Find(Exhibit exhibit, bool generated)
    {
        string name = generated ? exhibit.GeneratedFile : exhibit.HumanFile;
        string path = Path.Combine(_root, name);
        if (!generated)
        {
            return File.Exists(path) ? path : null;
        }

        if (File.Exists(path) && File.Exists(ReleasePath(exhibit)))
        {
            return path;
        }

        string local = Path.Combine(_localGenerated, exhibit.Key == "document" ? PackagedDocumentName : name);
        return File.Exists(local) ? local : null;
    }

    public async Task<string?> ReadLicenceAsync(Exhibit exhibit, CancellationToken cancellationToken)
    {
        string path = ReleasePath(exhibit);
        if (!File.Exists(path) || !File.Exists(Path.Combine(_root, exhibit.GeneratedFile)))
        {
            return null;
        }

        return await File.ReadAllTextAsync(path, cancellationToken);
    }

    private string ReleasePath(Exhibit exhibit) =>
        Path.Combine(_root, $"{Path.GetFileNameWithoutExtension(exhibit.GeneratedFile)}.licence.txt");
}
