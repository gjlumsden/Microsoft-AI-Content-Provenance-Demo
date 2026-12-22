namespace ContentProvenance.Detection;

public static class MarkerComparison
{
    public static bool IsPresent(Marker baseline, DetectionResult output) =>
        output.Markers.Any(marker => marker.Type == baseline.Type &&
            marker.Provider == baseline.Provider && marker.ModelName == baseline.ModelName);
}
