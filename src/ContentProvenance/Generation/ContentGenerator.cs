using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Serialization;
using ContentProvenance.Azure;
using Microsoft.Extensions.Options;

namespace ContentProvenance.Generation;

public sealed class ContentGenerator(
    AzureTransport transport, IOptions<AzureOptions> options, AvatarGenerator avatars)
{
    public const string SourceName = "ContentProvenance.Generation";

    private const string ImagePrompt =
        "Create an original landscape photograph of a fictional alpine valley with a lake in afternoon light.";
    private const string TextPrompt =
        "Write an original 400-word natural-history passage about a fictional alpine lake. Output only the passage.";
    private const string SpeechMarkUp =
        """
        <speak version="1.0" xml:lang="en-GB" xmlns="http://www.w3.org/2001/10/synthesis">
          <voice name="en-GB-SoniaNeural">
            Beyond the pine trees, a narrow path leads down to a lake. The shore is quiet at this hour.
            A breeze moves across the water. As the sun drops, the valley turns blue.
          </voice>
        </speak>
        """;
    private static readonly ActivitySource Source = new(SourceName);
    private readonly AzureOptions _options = options.Value;

    public bool Available(string kind) => kind switch
    {
        "image" => _options.OpenAiEndpoint is not null && !string.IsNullOrWhiteSpace(_options.ImageDeployment),
        "text" => _options.OpenAiEndpoint is not null && !string.IsNullOrWhiteSpace(_options.TextDeployment),
        "audio" => _options.SpeechEndpoint is not null && !string.IsNullOrWhiteSpace(_options.SpeechResourceId),
        "video" => avatars.Available,
        _ => false
    };

    public async Task<GeneratedContent> GenerateAsync(string kind, CancellationToken cancellationToken)
    {
        using Activity? activity = Source.StartActivity("Generate content");
        activity?.SetTag("provenance.modality", kind);
        return kind switch
        {
            "image" => await ImageAsync(cancellationToken),
            "text" => await TextAsync(cancellationToken),
            "audio" => await AudioAsync(cancellationToken),
            "video" => await avatars.GenerateAsync(cancellationToken),
            _ => throw new NotSupportedException($"Live generation is not configured for {kind}.")
        };
    }

    private async Task<GeneratedContent> ImageAsync(CancellationToken cancellationToken)
    {
        var endpoint = new Uri(_options.OpenAiEndpoint!, "/openai/v1/images/generations?api-version=preview");
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(new
            {
                model = _options.ImageDeployment,
                prompt = ImagePrompt,
                size = "1024x1024",
                n = 1,
                quality = "medium"
            })
        };
        using HttpResponseMessage response = await transport.SendAsync(request, cancellationToken);
        ImageResponse output = await AzureTransport.ReadAsync<ImageResponse>(response, cancellationToken);
        ImageEntry image = output.Data.Single();
        return new GeneratedContent(Convert.FromBase64String(image.Base64), "image/png", "foundry-landscape.png");
    }

    private async Task<GeneratedContent> TextAsync(CancellationToken cancellationToken)
    {
        var endpoint = new Uri(_options.OpenAiEndpoint!, "/openai/v1/chat/completions");
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(new
            {
                model = _options.TextDeployment,
                messages = new[] { new { role = "user", content = TextPrompt } },
                max_completion_tokens = 2500,
                reasoning_effort = "minimal"
            })
        };
        request.Headers.Add("x-ms-oai-enable-text-watermark", "true");
        using HttpResponseMessage response = await transport.SendAsync(request, cancellationToken);
        TextResponse output = await AzureTransport.ReadAsync<TextResponse>(response, cancellationToken);
        Choice choice = output.Choices.Single();
        string? passage = choice.Message.Content;
        if (choice.FinishReason != "stop" || string.IsNullOrWhiteSpace(passage))
        {
            throw new InvalidDataException($"Foundry did not complete the passage: {choice.FinishReason}.");
        }

        return new GeneratedContent(Encoding.UTF8.GetBytes(passage), "text/plain; charset=utf-8", "foundry-passage.txt");
    }

    private async Task<GeneratedContent> AudioAsync(CancellationToken cancellationToken)
    {
        var endpoint = new Uri(_options.SpeechEndpoint!, "/tts/cognitiveservices/v1");
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(SpeechMarkUp, Encoding.UTF8, "application/ssml+xml")
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/ssml+xml");
        request.Headers.Add("X-Microsoft-OutputFormat", "riff-24khz-16bit-mono-pcm");
        request.Headers.UserAgent.ParseAdd("ContentProvenance/1.0");
        using HttpResponseMessage response = await transport.SendAsync(request, cancellationToken, _options.SpeechResourceId);
        byte[] audio = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return new GeneratedContent(audio, "audio/wav", "speech-reading.wav");
    }

    private sealed record ImageResponse(IReadOnlyList<ImageEntry> Data);
    private sealed record ImageEntry([property: JsonPropertyName("b64_json")] string Base64);
    private sealed record TextResponse(IReadOnlyList<Choice> Choices);
    private sealed record Choice([property: JsonPropertyName("finish_reason")] string FinishReason, Message Message);
    private sealed record Message(string? Content);
}
