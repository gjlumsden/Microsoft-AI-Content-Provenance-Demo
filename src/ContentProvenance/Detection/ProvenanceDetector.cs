using System.Diagnostics;
using Azure;
using Azure.AI.ContentSafety;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using ContentProvenance.Azure;
using Microsoft.Extensions.Options;

namespace ContentProvenance.Detection;

public sealed class ProvenanceDetector(
    IOptions<AzureOptions> options, ILogger<ProvenanceDetector> logger,
    BlobServiceClient? storage = null, ContentProvenanceClient? detector = null)
{
    public const string SourceName = "ContentProvenance.Detection";
    private static readonly ActivitySource Source = new(SourceName);
    private readonly AzureOptions _options = options.Value;

    public bool Available => storage is not null && detector is not null;

    public async Task<DetectionResult> CheckAsync(
        string extension, Stream content, CancellationToken cancellationToken)
    {
        if (storage is null || detector is null)
        {
            return new DetectionResult(DetectionResult.Unavailable, []);
        }

        using Activity? activity = Source.StartActivity("Check file provenance");
        activity?.SetTag("provenance.extension", extension);
        BlobClient blob = storage.GetBlobContainerClient(_options.Container).GetBlobClient($"{Guid.NewGuid():N}{extension}");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(3));
        try
        {
            await blob.UploadAsync(content, cancellationToken: deadline.Token);
            DetectionResult result = await CheckBlobAsync(detector, blob.Uri, deadline.Token);
            activity?.SetTag("provenance.outcome", result.Outcome);
            return result;
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            throw new TimeoutException("The Azure file provenance check exceeded three minutes.", exception);
        }
        finally
        {
            await RemoveBlobAsync(blob);
        }
    }

    internal static DetectionResult MapResult(DetectProvenanceResult? result, string? operationId)
    {
        if (result is null)
        {
            throw new InvalidDataException("Azure did not return a provenance result.");
        }

        Marker[] markers = result.Results.Select(signal => new Marker
        {
            Type = signal.Type?.ToString() ?? throw new InvalidDataException("A provenance signal had no type."),
            Provider = signal.Provider,
            ModelName = signal.ModelName,
            Timestamp = signal.Timestamp
        }).ToArray();
        return new DetectionResult(result.Outcome.ToString(), markers, operationId);
    }

    private static async Task<DetectionResult> CheckBlobAsync(
        ContentProvenanceClient detector, Uri blob, CancellationToken cancellationToken)
    {
        var input = new DetectProvenanceOptions(new ProvenanceContent(blob));
        Operation<DetectProvenanceResult> operation = await detector.DetectAsync(
            WaitUntil.Started, input, cancellationToken);
        operation.GetRawResponse().Headers.TryGetValue("operation-id", out string? id);
        Response<DetectProvenanceResult> completed = await operation.WaitForCompletionAsync(cancellationToken);
        return MapResult(completed.Value, id);
    }

    private async Task RemoveBlobAsync(BlobClient blob)
    {
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await blob.DeleteIfExistsAsync(DeleteSnapshotsOption.IncludeSnapshots, cancellationToken: cleanup.Token);
        }
        catch (Exception exception) when (exception is RequestFailedException or OperationCanceledException)
        {
            logger.LogWarning(exception, "Could not delete the temporary provenance input; storage expiry applies.");
        }
    }
}
