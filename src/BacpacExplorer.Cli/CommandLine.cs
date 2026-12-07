namespace BacpacExplorer.Cli;

/// <summary>
/// Parses the CLI arguments and checks which options each command accepts or requires.
/// </summary>
/// <param name="Name">The command name.</param>
/// <param name="BacpacPath">The path to the input BACPAC.</param>
/// <param name="Options">The options supplied for this invocation.</param>
internal sealed record CommandLine(string Name, string BacpacPath, IReadOnlyDictionary<string, string> Options)
{
    public const string HelpText = """
        Inspect a BACPAC schema and data.

        bacpac tables <file.bacpac> [--search <text>]
        bacpac describe <file.bacpac> --schema <name> --table <name>
        bacpac rows <file.bacpac> --schema <name> --table <name> [--limit <count>] [--offset <count>]
        bacpac query <file.bacpac> (--sql <select> | --sql-file <path>) [--output <file.csv|file.xlsx>]
        bacpac batch <file.bacpac> --queries-file <queries.json>

        Search matches schema, table, and column names without regard to case.
        Describe and rows use the exact schema and table names returned by tables.
        Rows defaults to a limit of 50 and an offset of 0.
        Rows, query, and batch require SQL Server Express LocalDB.
        Batch reads a JSON array of read-only SELECT strings and returns results in order.
        Commands write JSON to stdout by default and errors to stderr.
        Query --output writes a new CSV or Excel file and leaves stdout empty.
        Exit codes are 0 for success, 1 for an operation failure, 2 for invalid usage, and 130 for cancellation.
        """;

    /// <summary>
    /// Recognizes an empty invocation, a help flag, or a help request for a known command.
    /// </summary>
    /// <param name="args">The command-line arguments without the executable name.</param>
    /// <returns>Whether to display help and exit.</returns>
    public static bool IsHelpRequest(string[] args) =>
        args is [] or ["--help" or "-h"]
        || (args is [var name, "--help" or "-h"] && GetAllowedOptions(name) is not null);

    /// <summary>
    /// Reads the command, BACPAC path, and option-value pairs.
    /// </summary>
    /// <param name="args">The command-line arguments without the executable name.</param>
    /// <returns>The arguments for a known command with its required options present.</returns>
    /// <exception cref="CommandUsageException">The command or its arguments are invalid.</exception>
    public static CommandLine Parse(string[] args)
    {
        if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]) || args[1].StartsWith('-'))
            throw new CommandUsageException("Specify a command and a BACPAC file.");

        var name = args[0];
        var allowedOptions = GetAllowedOptions(name);
        if (allowedOptions is null)
            throw new CommandUsageException("Specify a command and a BACPAC file.");

        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 2; index < args.Length; index += 2)
        {
            var option = args[index];
            if (!allowedOptions.Contains(option))
                throw new CommandUsageException($"Unknown option '{option}' for '{name}'.");

            if (index + 1 == args.Length || string.IsNullOrEmpty(args[index + 1]))
                throw new CommandUsageException($"Option '{option}' requires a value.");

            if (!options.TryAdd(option, args[index + 1]))
                throw new CommandUsageException($"Option '{option}' can only be specified once.");
        }

        if (name is "describe" or "rows" && (!options.ContainsKey("--schema") || !options.ContainsKey("--table")))
            throw new CommandUsageException($"The '{name}' command requires both --schema and --table.");

        if (name == "query" && options.ContainsKey("--sql") == options.ContainsKey("--sql-file"))
            throw new CommandUsageException("The 'query' command requires exactly one of --sql and --sql-file.");

        if (name == "batch" && !options.ContainsKey("--queries-file"))
            throw new CommandUsageException("The 'batch' command requires --queries-file.");

        return new CommandLine(name, args[1], options);
    }

    /// <summary>
    /// Looks up the option names accepted by a command.
    /// </summary>
    /// <param name="name">The command name.</param>
    /// <returns>The accepted options, or <see langword="null"/> for an unknown command.</returns>
    private static string[]? GetAllowedOptions(string name) =>
        name switch
        {
            "tables" => ["--search"],
            "describe" => ["--schema", "--table"],
            "rows" => ["--schema", "--table", "--limit", "--offset"],
            "query" => ["--sql", "--sql-file", "--output"],
            "batch" => ["--queries-file"],
            _ => null
        };
}

/// <summary>
/// Reports invalid CLI arguments or command input that should produce a usage error.
/// </summary>
/// <param name="message">The diagnostic to display on stderr.</param>
internal sealed class CommandUsageException(string message) : Exception(message);
