using Azure.AI.ContentSafety;
using Azure.Core;
using Azure.Identity;
using ContentProvenance.Azure;
using ContentProvenance.Detection;
using ContentProvenance.Exhibits;
using ContentProvenance.Generation;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Azure;
using Microsoft.OpenTelemetry;
using OpenTelemetry;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddUserSecrets<Program>(optional: true);
builder.WebHost.ConfigureKestrel(server =>
{
    server.ListenLocalhost(5082);
    server.Limits.MaxRequestBodySize = UploadRules.MaxRequestBytes;
});
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = UploadRules.MaxFileBytes);
builder.Services.AddProblemDetails();
builder.Services.AddRazorPages();
builder.Services.AddMemoryCache();

// Keep the local app on the same tenant and CLI identity used to provision the backend.
var credential = new DefaultAzureCredential(new DefaultAzureCredentialOptions
{
    TenantId = builder.Configuration[$"{AzureOptions.Section}:TenantId"],
    ExcludeEnvironmentCredential = true,
    ExcludeWorkloadIdentityCredential = true,
    ExcludeManagedIdentityCredential = true,
    ExcludeVisualStudioCredential = true,
    ExcludeVisualStudioCodeCredential = true
});
builder.Services.AddSingleton<TokenCredential>(credential);
builder.Services.AddOptions<AzureOptions>()
    .BindConfiguration(AzureOptions.Section)
    .Validate(options => options.UsesHttps(), "Configured Azure endpoints must use HTTPS.")
    .ValidateOnStart();

Uri? blobEndpoint = builder.Configuration.GetValue<Uri>($"{AzureOptions.Section}:BlobEndpoint");
Uri? detectorEndpoint = builder.Configuration.GetValue<Uri>($"{AzureOptions.Section}:DetectorEndpoint");
builder.Services.AddAzureClients(clients =>
{
    clients.UseCredential(credential);
    if (blobEndpoint is not null)
    {
        clients.AddBlobServiceClient(blobEndpoint);
    }

    if (detectorEndpoint is not null)
    {
        clients.AddClient<ContentProvenanceClient, ContentSafetyClientOptions>((_, identity) =>
        {
            var options = new ContentSafetyClientOptions(ContentSafetyClientOptions.ServiceVersion.V2026_09_01_Preview);
            options.Retry.MaxRetries = 1;
            options.Retry.MaxDelay = TimeSpan.FromSeconds(60);
            return new ContentProvenanceClient(detectorEndpoint, identity, options);
        });
    }
});

builder.Services.AddHttpClient(AzureTransport.ClientName, client =>
    {
        client.Timeout = TimeSpan.FromMinutes(3);
        client.MaxResponseContentBufferSize = 32 * 1_048_576;
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
    .RemoveAllLoggers();
builder.Services.AddSingleton<AzureTransport>();
builder.Services.AddSingleton<ExhibitFiles>();
builder.Services.AddSingleton<ProvenanceDetector>();
builder.Services.AddSingleton<ContentGenerator>();
builder.Services.AddSingleton<AvatarGenerator>();

string? insights = builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"];
if (!string.IsNullOrWhiteSpace(insights))
{
    builder.Services.AddOpenTelemetry()
        .UseMicrosoftOpenTelemetry(options =>
        {
            options.Exporters = ExportTarget.AzureMonitor;
            options.AzureMonitor.ConnectionString = insights;
            options.AzureMonitor.Credential = credential;
            options.AzureMonitor.TracesPerSecond = null;
            options.AzureMonitor.SamplingRatio = 1.0F;
        })
        .ConfigureResource(resource => resource.AddService("content-provenance"))
        .WithTracing(tracing => tracing.AddSource(ProvenanceDetector.SourceName, ContentGenerator.SourceName));
}

WebApplication app = builder.Build();
app.UseExceptionHandler();
app.UseStaticFiles();
app.MapRazorPages();
app.Run();

public partial class Program;
