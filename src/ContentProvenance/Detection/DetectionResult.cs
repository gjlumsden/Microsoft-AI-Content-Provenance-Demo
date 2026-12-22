namespace ContentProvenance.Detection;

public sealed record DetectionResult(string Outcome, IReadOnlyList<Marker> Markers, string? OperationId = null)
{
    public const string Detected = "ProvenanceDetected";
    public const string NotDetected = "NoProvenanceDetected";
    public const string Failed = "Failed";
    public const string Unavailable = "Unavailable";
    public const string RateLimited = "RateLimited";

    public bool Succeeded => Outcome is Detected or NotDetected;
}
