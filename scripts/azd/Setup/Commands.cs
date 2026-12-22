using System.Diagnostics;

namespace Setup;

internal static class Commands
{
    public static async Task<string> RunAsync(
        string command, string[] arguments, CancellationToken cancellationToken, string? input = null)
    {
        var settings = new ProcessStartInfo(command)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = input is not null
        };
        foreach (string argument in arguments)
        {
            settings.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(settings) ?? throw new InvalidOperationException($"Could not start {command}.");
        Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> errors = process.StandardError.ReadToEndAsync(cancellationToken);
        if (input is not null)
        {
            await process.StandardInput.WriteAsync(input.AsMemory(), cancellationToken);
            process.StandardInput.Close();
        }

        await process.WaitForExitAsync(cancellationToken);
        string result = await output;
        if (process.ExitCode != 0)
        {
            Console.Error.WriteLine(await errors);
            throw new InvalidOperationException($"{command} exited with code {process.ExitCode}.");
        }

        return result;
    }
}
