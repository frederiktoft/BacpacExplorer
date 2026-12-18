# BACPAC Explorer

BACPAC Explorer is a small Windows application for opening and inspecting SQL Server `.bacpac` files.

A BACPAC normally contains a database's structure and data. BACPAC Explorer lets you examine that content without manually restoring the database or installing SQL Server Management Studio.

## What can it do?

- Browse schemas, tables, columns, SQL data types, and nullable settings.
- Search the table list by schema, table, or column name.
- View stored rows in manageable pages.
- Inspect long or multiline cell values.
- Run read-only `SELECT` queries and view the results.
- Export loaded query results to Excel (`.xlsx`) or CSV (`.csv`).
- Follow the Windows app theme, or choose Light or Dark from the sun/moon icon menu at the top right. Your choice is remembered between launches.
- Optionally enable **Mica background** in the same menu for a wallpaper-tinted background with any theme (Windows 11 22H2 or later).
- Select the **ⓘ (About)** icon at the top right to see the version, commit hash, author, license, and GitHub repository link.

The original BACPAC file is never changed.

## Screenshots

![Browse database schemas, tables, and columns](screenshots/Screenshot-01.png)

![View stored table rows and complete cell values](screenshots/Screenshot-02.png)

![Run read-only queries and inspect their results](screenshots/Screenshot-03.png)

## What do I need?

- 64-bit Windows.
- The [Microsoft .NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0).
- [SQL Server Express LocalDB](https://learn.microsoft.com/en-us/sql/database-engine/configure-windows/sql-server-express-localdb) if you want to view rows or run queries.

LocalDB is the lightweight database component used by the application. You do not need a full SQL Server installation or SQL Server Management Studio. You can browse schemas and columns without LocalDB, but viewing data and querying require it.
If you have Visual Studio installed, you most likely already have the prerequisites installed as well.

## Getting started

1. Download `BacpacExplorer-win-x64.zip` from the [Releases page](https://github.com/frederiktoft/BacpacExplorer/releases).
2. Extract the ZIP to a folder.
3. Run `BacpacExplorer.exe`.
4. Select **Open BACPAC...** and choose your file.
5. Use the **Explorer** or **Query** tab.

For command-line use, run `bacpac.exe` from the extracted folder. See [Command line](#command-line) for examples. If no packaged release is available yet, see **Building from source** below.

## Exploring a BACPAC

The **Explorer** tab shows the database structure.

1. Select a table to see its columns.
2. Use the search box to narrow down a large database.
3. Select **Load Database Data...** when you also want to inspect stored rows.
4. Open the table's **Data** tab and move between pages as needed.
5. Select a cell to view its complete value, including long or multiline text.

The first data load may take a while because the BACPAC is imported into a temporary LocalDB database. It is reused until you open another BACPAC or close the application.

## Running a query

Open the **Query** tab, enter a `SELECT` statement, and select **Execute**. You can also choose a table in Explorer and use **Query Selected Table** as a starting point.

Queries are deliberately restricted:

- Only one read-only `SELECT` query can run at a time.
- Results are limited to 1,000 rows.
- Queries time out after 30 seconds.
- Queries cannot modify the database.

After running a query, select **Export**, then **Excel (.xlsx)** or **CSV (.csv)**, and choose where to save the file. Export saves the loaded results in their original query order without running the query again. Empty results export column headers only.

Excel exports include a bold, frozen header row and filters. Numbers, dates, and booleans use Excel cell types where supported; numbers exceeding Excel's 15 significant digits and dates with time zone offsets are saved as text to preserve their values. Text is stored as literal text. Values longer than Excel's 32,767-character cell limit require CSV instead.

CSV exports use UTF-8 with a BOM, comma separators, invariant numeric formatting, and quoting for commas, quotes, and line breaks. CSV contains plain values; spreadsheet applications decide how to interpret them when opening the file.

Both formats include column headers, export SQL `NULL` as blank cells, and retain the existing binary previews. If the query hit the 1,000-row limit, a notice appears before exporting those loaded rows.

## Temporary data and logs

Rows are imported into a temporary LocalDB database under your Windows user account. The application removes it when you open another BACPAC or exit normally. It also cleans up its own temporary databases left behind after a crash.

Diagnostic logs are written to a `Logs` folder beside the executable. If that folder is not writable, logs are stored in `%LOCALAPPDATA%\BacpacExplorer\Logs`. Query text, query results, connection strings, and complete BACPAC paths are not logged.

## Building from source

Developers need the .NET 10 SDK:

```powershell
dotnet build
dotnet test
dotnet run --project .\src\BacpacExplorer.App\BacpacExplorer.App.csproj
dotnet run --project .\src\BacpacExplorer.Cli\BacpacExplorer.Cli.csproj -- --help
```

To create the portable release ZIP:

```powershell
.\scripts\Publish-Portable.ps1
```

## Command line

The portable Windows ZIP includes `bacpac.exe` alongside `BacpacExplorer.exe`. The CLI uses the .NET 10 x64 runtime, which is included with the Desktop Runtime listed above. `tables` and `describe` read schema metadata directly. `rows`, `query`, and `batch` require SQL Server Express LocalDB and import the BACPAC into a temporary database for each invocation.

Run these commands from the extracted folder:

```powershell
$bacpac = '.\bacpac.exe'
& $bacpac --help
& $bacpac tables '.\sample.bacpac' --search customer
& $bacpac describe '.\sample.bacpac' --schema dbo --table Customers
& $bacpac rows '.\sample.bacpac' --schema dbo --table Customers --limit 20 --offset 0
& $bacpac query '.\sample.bacpac' --sql 'SELECT TOP (10) * FROM dbo.Customers'
& $bacpac query '.\sample.bacpac' --sql 'SELECT TOP (10) * FROM dbo.Customers' --output '.\customers.csv'
& $bacpac query '.\sample.bacpac' --sql-file '.\report.sql' --output '.\report.xlsx'
& $bacpac batch '.\sample.bacpac' --queries-file '.\queries.json'
```

`tables` returns a JSON array with `schema` and `name` fields. The optional search matches schema, table, or column names without regard to case. A search with no matches returns `[]`.

`describe` takes the exact schema and table names from `tables` and returns a JSON object with `schema`, `name`, and `columns`. Each column has `name`, `sqlType`, and `isNullable` fields.

`rows` uses the exact schema and table names and returns `columns`, `rows`, `offset`, `pageSize`, `hasNextPage`, and `hasPreviousPage`. The default limit is 50, the maximum is 1,000, and the default offset is 0. Use a `query` with an explicit `ORDER BY` when you need reproducible ordering across invocations.

`query` accepts a single read-only `SELECT` from `--sql` or `--sql-file`. It returns `columns`, `rows`, `wasTruncated`, `elapsed` (a duration string), and `messages`. The SQL command times out after 30 seconds, and at most 1,000 rows are returned. Both `rows` and `query` return each row as an array in column order and represent SQL `NULL` as JSON `null`.

Use `query --output` to write the result to a new `.csv` or `.xlsx` file. Extension matching is case-insensitive. Export leaves stdout empty and reports truncation on stderr if the query hit the row cap. An existing output file causes an error.

`batch` accepts a non-empty JSON array of SQL strings in `--queries-file`. For example, `queries.json` can contain:

```json
[
  "SELECT COUNT(*) AS CustomerCount FROM dbo.Customers",
  "SELECT TOP (10) * FROM dbo.Customers ORDER BY CustomerID"
]
```

`batch` imports the BACPAC once and runs the queries in order. It writes one JSON array containing a `query` result for each statement, with the same read-only restrictions, timeout, and row cap per query. A SQL failure stops the batch, reports the one-based query position on stderr, and leaves stdout empty. Malformed query lists are rejected before the import.

Commands write JSON to stdout by default and errors to stderr. Exit codes are `0` for success, `1` for an operation failure, `2` for invalid command arguments, and `130` for Ctrl+C cancellation. `--help` prints usage text.

## Future
If I ever get around to it, I would eventually make this a web based application instead of a WPF desktop application, maybe build it in Blazor. Making it a WPF application was just faster to get going and iterate on. The core logic has been decoupled as much as possible from the presentation layer, so it should not be that big of a task. Eventually.

## AI usage disclosure
This application has initially been almost exclusively created with GPT 5.6 Sol. With that said, I have been a developer since 2008 and professionally since 2011, it has been created under my strict requirements and guidelines using my long time experience as a developer.

## License

Copyright (c) 2026 Frederik Rex Rytter Toft.

BACPAC Explorer is licensed under [GNU GPL version 3 only](LICENSE) (`GPL-3.0-only`). Forks must preserve the applicable copyright and license notices and clearly distinguish themselves from the original project.

The executables include third-party packages under their own licenses (MIT, Apache 2.0 and Microsoft license terms); see [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
