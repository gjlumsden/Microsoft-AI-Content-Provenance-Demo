namespace ContentProvenance.Detection;

public sealed record Marker
{
    public required string Type { get; init; }
    public string? Provider { get; init; }
    public string? ModelName { get; init; }
    public DateTimeOffset? Timestamp { get; init; }
}
