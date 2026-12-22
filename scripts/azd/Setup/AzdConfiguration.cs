using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Core;
using Azure.Identity;

namespace Setup;

internal static class AzdConfiguration
{
    private const string WatermarkMode = "RequestControlled";
    private const string Project = "src/ContentProvenance";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public static async Task ApplyAsync(HttpClient client, CancellationToken cancellationToken)
    {
        Dictionary<string, string> values = await ReadAzdAsync(cancellationToken);
        string root = $"/subscriptions/{values["AZURE_SUBSCRIPTION_ID"]}/resourceGroups/{values["AZURE_RESOURCE_GROUP"]}";
        var credential = new AzureDeveloperCliCredential();
        AccessToken token = await credential.GetTokenAsync(new TokenRequestContext(["https://management.azure.com/.default"]),
            cancellationToken);
        var arm = new Uri("https://management.azure.com");

        string deployment = $"{root}/providers/Microsoft.CognitiveServices/accounts/{values["PROVENANCE_FOUNDRY_ACCOUNT"]}"
            + $"/deployments/{values["PROVENANCE_TEXT_DEPLOYMENT"]}?api-version=2026-09-15-preview";
        Console.WriteLine("Checking that the Foundry deployment uses RequestControlled text watermarking.");
        await SetWatermarkAsync(client, new Uri(arm, deployment), token.Token, cancellationToken);

        string monitor = $"{root}/providers/Microsoft.Insights/components/{values["PROVENANCE_MONITOR_NAME"]}"
            + "?api-version=2020-02-02";
        Console.WriteLine("Reading Application Insights configuration.");
        Monitor monitorSettings = await ReadAsync<Monitor>(client, new Uri(arm, monitor), token.Token, cancellationToken);
        Dictionary<string, string> settings = LocalSettings(values, monitorSettings.Properties.ConnectionString);
        await Commands.RunAsync("dotnet", ["user-secrets", "set", "--project", Project],
            cancellationToken, JsonSerializer.Serialize(settings));
        Console.WriteLine("Saved the local Azure settings in .NET user secrets.");
    }

    private static async Task<Dictionary<string, string>> ReadAzdAsync(CancellationToken cancellationToken)
    {
        string output = await Commands.RunAsync("azd", ["env", "get-values"], cancellationToken);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int delimiter = line.IndexOf('=');
            if (delimiter > 0)
            {
                values.Add(line[..delimiter], line[(delimiter + 1)..].Trim().Trim('"'));
            }
        }

        return values;
    }

    private static Dictionary<string, string> LocalSettings(Dictionary<string, string> values, string insights) =>
        new(StringComparer.Ordinal)
        {
            ["Provenance:DetectorEndpoint"] = values["PROVENANCE_DETECTOR_ENDPOINT"],
            ["Provenance:TenantId"] = values["AZURE_TENANT_ID"],
            ["Provenance:BlobEndpoint"] = values["PROVENANCE_BLOB_ENDPOINT"],
            ["Provenance:OpenAiEndpoint"] = values["PROVENANCE_OPENAI_ENDPOINT"],
            ["Provenance:ImageDeployment"] = values["PROVENANCE_IMAGE_DEPLOYMENT"],
            ["Provenance:TextDeployment"] = values["PROVENANCE_TEXT_DEPLOYMENT"],
            ["Provenance:SpeechEndpoint"] = values["PROVENANCE_SPEECH_ENDPOINT"],
            ["Provenance:SpeechResourceId"] = values["PROVENANCE_SPEECH_RESOURCE_ID"],
            ["APPLICATIONINSIGHTS_CONNECTION_STRING"] = insights
        };

    private static async Task SetWatermarkAsync(
        HttpClient client, Uri address, string token, CancellationToken cancellationToken)
    {
        ModelDeployment existing = await ReadAsync<ModelDeployment>(client, address, token, cancellationToken);
        if (existing.Properties.TextWatermarking == WatermarkMode)
        {
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Patch, address)
        {
            Content = JsonContent.Create(new { properties = new { textWatermarking = WatermarkMode } })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        ModelDeployment updated = await ReadAsync<ModelDeployment>(client, address, token, cancellationToken);
        if (updated.Properties.TextWatermarking != WatermarkMode)
        {
            throw new InvalidOperationException("The Foundry deployment does not report RequestControlled text watermarking after the update.");
        }
    }

    private static async Task<T> ReadAsync<T>(
        HttpClient client, Uri address, string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(Options, cancellationToken)
            ?? throw new InvalidDataException("Azure Resource Manager returned an empty response.");
    }

    private sealed record ModelDeployment(DeploymentProperties Properties);
    private sealed record DeploymentProperties
    {
        public string? TextWatermarking { get; init; }
    }

    private sealed record Monitor(MonitorProperties Properties);
    private sealed record MonitorProperties(string ConnectionString);
}
