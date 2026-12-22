namespace ContentProvenance.Detection;

public static class UploadRules
{
    public const long MaxFileBytes = 100_000_000;
    public const long MaxRequestBytes = (2 * MaxFileBytes) + 1_048_576;

    public static string? Check(string acceptedExtensions, string fileName, long length)
    {
        string extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (!acceptedExtensions.Split(',').Contains(extension, StringComparer.Ordinal))
        {
            return "Choose a supported file format for this content type.";
        }

        if (length <= 0)
        {
            return "Choose a file that is not empty.";
        }

        (long limit, string description) = extension switch
        {
            ".html" or ".htm" => (4 * 1_048_576, "4 MiB"),
            ".rtf" => (16 * 1_048_576, "16 MiB"),
            _ => (MaxFileBytes, "100 MB")
        };
        return length > limit ? $"Choose a file no larger than {description}." : null;
    }
}
