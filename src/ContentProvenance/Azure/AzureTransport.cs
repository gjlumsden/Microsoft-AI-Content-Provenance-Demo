using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Azure.Core;

namespace ContentProvenance.Azure;

public sealed class AzureTransport(IHttpClientFactory clients, TokenCredential credential)
{
    public const string ClientName = "ProvenanceAzure";

    private static readonly TokenRequestContext CognitiveServices =
        new(["https://cognitiveservices.azure.com/.default"]);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken) =>
        await response.Content.ReadFromJsonAsync<T>(Options, cancellationToken)
        ?? throw new InvalidDataException("Azure returned an empty JSON response.");

    public async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken, string? speechResourceId = null,
        HttpStatusCode? acceptedStatus = null)
    {
        AccessToken token = await credential.GetTokenAsync(CognitiveServices, cancellationToken);
        string value = speechResourceId is null ? token.Token : $"aad#{speechResourceId}#{token.Token}";
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", value);
        if (request.Content is not null)
        {
            await request.Content.LoadIntoBufferAsync(cancellationToken);
        }

        using HttpClient client = clients.CreateClient(ClientName);
        HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode || response.StatusCode == acceptedStatus)
        {
            return response;
        }

        using (response)
        {
            string code = await ReadErrorCodeAsync(response, cancellationToken);
            throw new HttpRequestException(
                $"Azure rejected {request.Method} {request.RequestUri?.AbsolutePath} with HTTP {(int)response.StatusCode} ({code}).",
                inner: null, response.StatusCode);
        }
    }

    private static async Task<string> ReadErrorCodeAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentType?.MediaType != "application/json")
        {
            return "no service error code";
        }

        try
        {
            ServiceError? error = await response.Content.ReadFromJsonAsync<ServiceError>(Options, cancellationToken);
            return error?.Error?.Code ?? "no service error code";
        }
        catch (JsonException)
        {
            return "invalid service error JSON";
        }
    }

    private sealed record ServiceError(ErrorDetails? Error);
    private sealed record ErrorDetails(string? Code);
}
