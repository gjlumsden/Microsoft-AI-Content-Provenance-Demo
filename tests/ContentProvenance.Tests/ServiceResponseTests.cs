using System.ClientModel.Primitives;
using System.Text;
using Azure.AI.ContentSafety;
using ContentProvenance.Azure;
using ContentProvenance.Detection;
using ContentProvenance.Generation;

namespace ContentProvenance.Tests;

public sealed class ServiceResponseTests
{
    [Fact]
    public async Task ReadDetectorResponse_PreservesMultipleDetectedSignalsAsync()
    {
        ProvenanceDetectOperation operation = await ReadDetectorFixtureAsync("ProvenanceDetected.json");
        DetectionResult result = ProvenanceDetector.MapResult(operation.Result, operation.Id.ToString());

        Assert.Equal("ProvenanceDetected", result.Outcome);
        Assert.Collection(result.Markers,
            watermark =>
            {
                Assert.Equal("Watermark", watermark.Type);
                Assert.Equal("Microsoft", watermark.Provider);
                Assert.Equal("Azure OpenAI ImageGen", watermark.ModelName);
                Assert.NotNull(watermark.Timestamp);
            },
            credential => Assert.Equal("C2PA", credential.Type));
    }

    [Fact]
    public async Task ReadDetectorResponse_NoSignalsDoesNotRequireAResultsArrayAsync()
    {
        ProvenanceDetectOperation operation = await ReadDetectorFixtureAsync("NoProvenanceDetected.json");
        DetectionResult result = ProvenanceDetector.MapResult(operation.Result, operation.Id.ToString());

        Assert.Equal("NoProvenanceDetected", result.Outcome);
        Assert.Empty(result.Markers);
    }

    [Fact]
    public async Task ReadAvatarResponse_PendingJobDoesNotRequireAnOutputUrlAsync()
    {
        using var response = new HttpResponseMessage
        {
            Content = new StringContent("""{"id":"origin-job","status":"Running"}""", Encoding.UTF8, "application/json")
        };
        AvatarGenerator.AvatarOperation operation =
            await AzureTransport.ReadAsync<AvatarGenerator.AvatarOperation>(response, CancellationToken.None);

        Assert.Equal(AvatarGenerator.AvatarStatus.Running, operation.Status);
        Assert.Null(operation.Outputs);
    }

    [Fact]
    public void Compare_OnlyMatchesTheOriginalSignalAndSource()
    {
        var marker = new Marker { Type = "Watermark", Provider = "Microsoft", ModelName = "Azure OpenAI ImageGen" };
        var differentSource = new DetectionResult(DetectionResult.Detected, [marker with { ModelName = "Other model" }]);
        var unchanged = new DetectionResult(DetectionResult.Detected, [marker]);

        Assert.False(MarkerComparison.IsPresent(marker, differentSource));
        Assert.True(MarkerComparison.IsPresent(marker, unchanged));
    }

    private static async Task<ProvenanceDetectOperation> ReadDetectorFixtureAsync(string name)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        string json = await File.ReadAllTextAsync(path);
        return ModelReaderWriter.Read<ProvenanceDetectOperation>(BinaryData.FromString(json))
            ?? throw new InvalidDataException("The Azure response fixture is empty.");
    }
}
