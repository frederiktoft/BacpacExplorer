using System.Globalization;
using System.Text.Json;
using BacpacExplorer.Core.Bacpac;
using BacpacExplorer.Core.Database;
using BacpacExplorer.Core.Exporting;
using BacpacExplorer.Core.Models;
using BacpacExplorer.Core.Querying;

namespace BacpacExplorer.Cli;

/// <summary>
/// Runs CLI commands with the shared BACPAC, LocalDB, querying, and export services.
/// </summary>
internal static class BacpacCommands
{
    /// <summary>
    /// Runs the requested command against its BACPAC.
    /// </summary>
    /// <param name="command">The parsed command and its options.</param>
    /// <param name="cancellationToken">The token that cancels command execution.</param>
    /// <returns>The result to serialize, or <see langword="null"/> after a file export.</returns>
    public static async Task<object?> ExecuteAsync(CommandLine command, CancellationToken cancellationToken) =>
        command.Name switch
        {
            "tables" => await ListTablesAsync(command, cancellationToken),
            "describe" => await DescribeTableAsync(command, cancellationToken),
            "rows" => await ReadRowsAsync(command, cancellationToken),
            "query" => await QueryAsync(command, cancellationToken),
            "batch" => await QueryBatchAsync(command, cancellationToken),
            _ => throw new CommandUsageException($"Unknown command '{command.Name}'.")
        };

    /// <summary>
    /// Lists tables, optionally filtering by schema, table, or column name.
    /// </summary>
    /// <param name="command">The input BACPAC and optional search text.</param>
    /// <param name="cancellationToken">The token that cancels schema reading.</param>
    /// <returns>The matching schema and table names.</returns>
    private static async Task<object> ListTablesAsync(CommandLine command, CancellationToken cancellationToken)
    {
        var database = await new BacpacReader().ReadAsync(command.BacpacPath, cancellationToken);
        var tables = database.Schemas.SelectMany(schema => schema.Tables);
        var search = command.Options.GetValueOrDefault("--search")?.Trim();

        if (!string.IsNullOrEmpty(search))
        {
            tables = tables.Where(table =>
                table.Schema.Contains(search, StringComparison.OrdinalIgnoreCase)
                || table.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                || table.Columns.Any(column => column.Name.Contains(search, StringComparison.OrdinalIgnoreCase)));
        }

        return tables.Select(table => new { table.Schema, table.Name });
    }

    /// <summary>
    /// Reads a table's name and column metadata without importing its data.
    /// </summary>
    /// <param name="command">The input BACPAC and exact schema and table names.</param>
    /// <param name="cancellationToken">The token that cancels schema reading.</param>
    /// <returns>The table's columns with SQL types and nullability.</returns>
    private static async Task<object> DescribeTableAsync(CommandLine command, CancellationToken cancellationToken)
    {
        var (_, table) = await ReadTableAsync(command, cancellationToken);
        return new
        {
            table.Schema,
            table.Name,
            Columns = table.Columns.Select(column => new
            {
                column.Name,
                column.SqlType,
                column.IsNullable
            })
        };
    }

    /// <summary>
    /// Imports a BACPAC and reads one page from a table selected by schema and name.
    /// </summary>
    /// <param name="command">The input BACPAC, table names, and optional page bounds.</param>
    /// <param name="cancellationToken">The token that cancels schema reading, import, and page retrieval.</param>
    /// <returns>The rows, columns, and paging information.</returns>
    private static async Task<DataPage> ReadRowsAsync(CommandLine command, CancellationToken cancellationToken)
    {
        var (offset, pageSize) = ReadPageBounds(command.Options);
        var (database, table) = await ReadTableAsync(command, cancellationToken);

        await using var import = new LocalDbTemporaryDatabase();
        await import.PrepareAsync(database.FilePath, cancellationToken: cancellationToken);

        var browser = new SqlDataBrowser(import.ConnectionString);
        return await browser.ReadPageAsync(table, offset, pageSize, cancellationToken);
    }

    /// <summary>
    /// Runs one read-only query and exports the results when an output file is specified.
    /// </summary>
    /// <param name="command">The input BACPAC, SQL source, and optional export destination.</param>
    /// <param name="cancellationToken">The token that cancels input reading, import, querying, and export.</param>
    /// <returns>The query result, or <see langword="null"/> after a file export.</returns>
    private static async Task<QueryResult?> QueryAsync(CommandLine command, CancellationToken cancellationToken)
    {
        var outputPath = command.Options.GetValueOrDefault("--output");
        IQueryResultExporter? exporter = Path.GetExtension(outputPath)?.ToLowerInvariant() switch
        {
            ".csv" => new CsvQueryResultExporter(),
            ".xlsx" => new ExcelQueryResultExporter(),
            _ => null
        };

        if (outputPath is not null)
        {
            if (exporter is null)
                throw new CommandUsageException("--output requires a .csv or .xlsx file extension.");

            outputPath = Path.GetFullPath(outputPath);
            if (File.Exists(outputPath))
                throw new IOException($"Output file '{outputPath}' already exists.");
        }

        var sqlText = command.Options.TryGetValue("--sql-file", out var sqlFile)
            ? await File.ReadAllTextAsync(sqlFile, cancellationToken)
            : command.Options["--sql"];
        if (string.IsNullOrWhiteSpace(sqlText))
            throw new CommandUsageException("Provide a read-only SELECT statement.");

        EnsureBacpacExists(command.BacpacPath);

        QueryResult result;
        await using (var import = new LocalDbTemporaryDatabase())
        {
            await import.PrepareAsync(command.BacpacPath, cancellationToken: cancellationToken);
            var queryService = new ReadOnlySqlQueryService(import.ConnectionString, import.ReadOnlyUserName);
            result = await queryService.ExecuteAsync(sqlText, cancellationToken);
        }

        if (exporter is null || outputPath is null)
            return result;

        WriteQueryExport(exporter, result, outputPath, cancellationToken);
        if (result.WasTruncated)
            Console.Error.WriteLine($"Query results were truncated. Exported {result.Rows.Count} rows.");

        return null;
    }

    /// <summary>
    /// Runs the query list in order against one temporary LocalDB import.
    /// </summary>
    /// <param name="command">The input BACPAC and path to the JSON query list.</param>
    /// <param name="cancellationToken">The token that cancels input reading, import, and querying.</param>
    /// <returns>One result per query, in input order.</returns>
    private static async Task<QueryResult[]> QueryBatchAsync(CommandLine command, CancellationToken cancellationToken)
    {
        var queries = await ReadQueryListAsync(command.Options["--queries-file"], cancellationToken);
        EnsureBacpacExists(command.BacpacPath);

        var results = new QueryResult[queries.Length];
        await using var import = new LocalDbTemporaryDatabase();
        await import.PrepareAsync(command.BacpacPath, cancellationToken: cancellationToken);

        var queryService = new ReadOnlySqlQueryService(import.ConnectionString, import.ReadOnlyUserName);
        for (var index = 0; index < queries.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                results[index] = await queryService.ExecuteAsync(queries[index], cancellationToken);
            }
            catch (QueryExecutionException exception)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw new QueryExecutionException($"Query {index + 1} failed: {exception.Message}", exception);
            }
        }

        return results;
    }

    /// <summary>
    /// Finds a table by its exact schema and name in the BACPAC metadata.
    /// </summary>
    /// <param name="command">The input BACPAC and requested schema and table names.</param>
    /// <param name="cancellationToken">The token that cancels schema reading.</param>
    /// <returns>The resolved BACPAC and table metadata.</returns>
    /// <exception cref="InvalidOperationException">The requested table was not found.</exception>
    private static async Task<(BacpacDatabase Database, DatabaseTable Table)> ReadTableAsync(
        CommandLine command,
        CancellationToken cancellationToken)
    {
        var schemaName = command.Options["--schema"];
        var tableName = command.Options["--table"];
        var database = await new BacpacReader().ReadAsync(command.BacpacPath, cancellationToken);
        var table = database.Schemas
            .SelectMany(schema => schema.Tables)
            .FirstOrDefault(candidate => candidate.Schema == schemaName && candidate.Name == tableName);

        if (table is null)
            throw new InvalidOperationException($"Table '{tableName}' in schema '{schemaName}' was not found.");

        return (database, table);
    }

    /// <summary>
    /// Reads the requested row offset and page size, using defaults for absent options.
    /// </summary>
    /// <param name="options">The options supplied to the rows command.</param>
    /// <returns>The non-negative offset and bounded page size.</returns>
    /// <exception cref="CommandUsageException">The supplied bounds are invalid.</exception>
    private static (int Offset, int PageSize) ReadPageBounds(IReadOnlyDictionary<string, string> options)
    {
        var pageSize = 50;
        if (options.TryGetValue("--limit", out var limitText)
            && (!int.TryParse(limitText, NumberStyles.None, CultureInfo.InvariantCulture, out pageSize)
                || pageSize is < 1 or > SqlDataBrowser.MaximumPageSize))
        {
            throw new CommandUsageException($"--limit must be an integer from 1 to {SqlDataBrowser.MaximumPageSize}.");
        }

        var offset = 0;
        if (options.TryGetValue("--offset", out var offsetText)
            && !int.TryParse(offsetText, NumberStyles.None, CultureInfo.InvariantCulture, out offset))
        {
            throw new CommandUsageException("--offset must be a non-negative integer.");
        }

        return (offset, pageSize);
    }

    /// <summary>
    /// Reads and validates the JSON query list before a BACPAC import starts.
    /// </summary>
    /// <param name="path">The path to the JSON query list.</param>
    /// <param name="cancellationToken">The token that cancels reading the list.</param>
    /// <returns>A non-empty array of non-blank SQL strings.</returns>
    /// <exception cref="CommandUsageException">The JSON or query list contents are invalid.</exception>
    private static async Task<string[]> ReadQueryListAsync(string path, CancellationToken cancellationToken)
    {
        string[]? queries;
        try
        {
            await using var file = File.OpenRead(path);
            queries = await JsonSerializer.DeserializeAsync<string[]>(file, cancellationToken: cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new CommandUsageException($"--queries-file must contain a JSON array of SQL strings. {exception.Message}");
        }

        if (queries is null or [])
            throw new CommandUsageException("--queries-file must contain at least one SQL string.");

        var emptyQuery = Array.FindIndex(queries, string.IsNullOrWhiteSpace);
        if (emptyQuery >= 0)
            throw new CommandUsageException($"Query {emptyQuery + 1} must be a non-empty SQL string.");

        return queries;
    }

    /// <summary>
    /// Checks the input path before starting LocalDB for a query command.
    /// </summary>
    /// <param name="path">The path to the input BACPAC.</param>
    /// <exception cref="FileNotFoundException">The path does not identify an existing file.</exception>
    private static void EnsureBacpacExists(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"BACPAC file '{path}' was not found.");
    }

    /// <summary>
    /// Writes a complete export to a new file without overwriting an existing destination.
    /// </summary>
    /// <param name="exporter">The exporter selected for the destination extension.</param>
    /// <param name="result">The completed query result.</param>
    /// <param name="outputPath">The full path to the requested export file.</param>
    /// <param name="cancellationToken">The token checked before writing and before publishing the file.</param>
    private static void WriteQueryExport(
        IQueryResultExporter exporter,
        QueryResult result,
        string outputPath,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var directory = Path.GetDirectoryName(outputPath)!;
        var temporaryPath = Path.Combine(directory, $".bacpac-{Guid.NewGuid():N}.tmp");
        var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            using (stream)
                exporter.Write(result, stream);

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, outputPath);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
