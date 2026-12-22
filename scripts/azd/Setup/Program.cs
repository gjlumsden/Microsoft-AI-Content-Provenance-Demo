using Setup;

using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
using var operation = new CancellationTokenSource(TimeSpan.FromMinutes(8));

try
{
    switch (args)
    {
        case ["configure"]:
            await AzdConfiguration.ApplyAsync(client, operation.Token);
            await LicensedExhibits.PrepareAsync(client, operation.Token);
            return 0;
        case ["exhibits"]:
            await LicensedExhibits.PrepareAsync(client, operation.Token);
            return 0;
        default:
            Console.Error.WriteLine("Run 'configure' after you provision Azure resources. Run 'exhibits' to prepare the human-created files.");
            return 2;
    }
}
catch (Exception exception) when (exception is HttpRequestException or IOException or
    InvalidOperationException or OperationCanceledException or Azure.Identity.AuthenticationFailedException)
{
    Console.Error.WriteLine($"Origin Desk setup failed: {exception.Message}");
    return 1;
}
