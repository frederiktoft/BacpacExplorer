using System.Text.Json;
using BacpacExplorer.Core.Bacpac;
using BacpacExplorer.Core.Database;
using BacpacExplorer.Core.Querying;
using Microsoft.Data.SqlClient;

namespace BacpacExplorer.Cli;

/// <summary>
/// Runs the CLI and owns console output, exit codes, and cancellation.
/// </summary>
internal static class Program
{
    /// <summary>
    /// Runs one command and writes its JSON result or a diagnostic to the appropriate stream.
    /// </summary>
    /// <param name="args">The command-line arguments without the executable name.</param>
    /// <returns>The process exit code.</returns>
    public static async Task<int> Main(string[] args)
    {
        if (CommandLine.IsHelpRequest(args))
        {
            Console.WriteLine(CommandLine.HelpText);
            return 0;
        }

        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

        Console.CancelKeyPress += cancelHandler;
        try
        {
            var command = CommandLine.Parse(args);
            var result = await BacpacCommands.ExecuteAsync(command, cancellation.Token);
            if (result is not null)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                Console.WriteLine(JsonSerializer.Serialize(result, JsonSerializerOptions.Web));
            }

            return 0;
        }
        catch (CommandUsageException exception)
        {
            Console.Error.WriteLine(exception.Message);
            Console.Error.WriteLine("Run 'bacpac --help' for usage.");
            return 2;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Console.Error.WriteLine("Operation canceled.");
            return 130;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or BacpacReadException or TemporaryDatabaseException or QueryExecutionException
            or SqlException or InvalidOperationException)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }
}
