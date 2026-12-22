using System.Net;
using System.Text.Json.Serialization;
using ContentProvenance.Azure;
using Microsoft.Extensions.Options;
using OpenTelemetry;

namespace ContentProvenance.Generation;

public sealed class AvatarGenerator(
    IHttpClientFactory clients, AzureTransport transport, IOptions<AzureOptions> options,
    ILogger<AvatarGenerator> logger)
{
    private const string ApiVersion = "2024-08-01";
    private readonly AzureOptions _options = options.Value;

    public bool Available => _options.SpeechEndpoint is not null;

    public async Task<GeneratedContent> GenerateAsync(CancellationToken cancellationToken)
    {
        var uri = new Uri(_options.SpeechEndpoint!, $"/avatar/batchsyntheses/{Guid.NewGuid():N}?api-version={ApiVersion}");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(4));

        try
        {
            await SubmitAsync(uri, deadline.Token);
            Uri output = await WaitForOutputAsync(uri, deadline.Token);
            using HttpClient client = clients.CreateClient(AzureTransport.ClientName);
            return await DownloadAsync(client, output, deadline.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The Azure Speech avatar job exceeded four minutes.", exception);
        }
        finally
        {
            await DeleteAsync(uri);
        }
    }

    private async Task SubmitAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, uri);
        request.Content = JsonContent.Create(new
        {
            inputKind = "SSML",
            inputs = new[] { new
            {
                content = """
                    <speak version="1.0" xml:lang="en-GB" xmlns="http://www.w3.org/2001/10/synthesis">
                      <voice name="en-GB-SoniaNeural">Beneath the mountain, a narrow path leads down to a lake.</voice>
                    </speak>
                    """
            } },
            properties = new { timeToLiveInHours = 1 },
            avatarConfig = new
            {
                talkingAvatarCharacter = "lisa",
                talkingAvatarStyle = "graceful-sitting",
                videoFormat = "mp4",
                videoCodec = "h264"
            }
        });
        using HttpResponseMessage response = await transport.SendAsync(request, cancellationToken);
    }

    private async Task<Uri> WaitForOutputAsync(Uri uri, CancellationToken cancellationToken)
    {
        while (true)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using HttpResponseMessage response = await transport.SendAsync(request, cancellationToken);
            AvatarOperation operation = await AzureTransport.ReadAsync<AvatarOperation>(response, cancellationToken);
            if (operation.Status is AvatarStatus.Succeeded)
            {
                return operation.Outputs?.Result ?? throw new InvalidDataException("Speech did not return a video URL.");
            }

            if (operation.Status is AvatarStatus.Failed)
            {
                throw new InvalidDataException("Azure Speech could not synthesise the avatar video.");
            }

            await Task.Delay(TimeSpan.FromSeconds(4), cancellationToken);
        }
    }

    private static async Task<GeneratedContent> DownloadAsync(
        HttpClient client, Uri output, CancellationToken cancellationToken)
    {
        if (output.Scheme != Uri.UriSchemeHttps || !output.Host.EndsWith(".blob.core.windows.net", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Azure Speech did not return a supported Azure Blob video URL.");
        }

        // The signed Blob URL authorises this request. Do not attach the Speech token or trace the URL.
        using IDisposable scope = SuppressInstrumentationScope.Begin();
        using HttpResponseMessage response = await client.GetAsync(output, cancellationToken);
        response.EnsureSuccessStatusCode();
        byte[] video = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return new GeneratedContent(video, "video/mp4", "speech-avatar.mp4");
    }

    private async Task DeleteAsync(Uri uri)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, uri);
            using HttpResponseMessage response =
                await transport.SendAsync(request, deadline.Token, acceptedStatus: HttpStatusCode.NotFound);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or
            global::Azure.Identity.AuthenticationFailedException)
        {
            logger.LogWarning(exception, "Could not delete the Speech avatar job; its one-hour expiry applies.");
        }
    }

    internal sealed record AvatarOperation
    {
        public required AvatarStatus Status { get; init; }
        public AvatarOutput? Outputs { get; init; }
    }

    internal sealed record AvatarOutput(Uri Result);

    [JsonConverter(typeof(JsonStringEnumConverter<AvatarStatus>))]
    internal enum AvatarStatus
    {
        NotStarted,
        Running,
        Succeeded,
        Failed
    }
}
