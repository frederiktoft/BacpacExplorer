[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$artifactsDirectory = Join-Path $repositoryRoot 'artifacts'
$publishDirectory = Join-Path $artifactsDirectory 'BacpacExplorer-win-x64'
$archivePath = Join-Path $artifactsDirectory 'BacpacExplorer-win-x64.zip'
$appProjectPath = Join-Path $repositoryRoot 'src\BacpacExplorer.App\BacpacExplorer.App.csproj'
$cliProjectPath = Join-Path $repositoryRoot 'src\BacpacExplorer.Cli\BacpacExplorer.Cli.csproj'
$licensePath = Join-Path $repositoryRoot 'LICENSE'
$noticesPath = Join-Path $repositoryRoot 'THIRD-PARTY-NOTICES.txt'

if (Test-Path -LiteralPath $publishDirectory)
{
    $resolvedPublishDirectory = [System.IO.Path]::GetFullPath($publishDirectory)
    if (-not $resolvedPublishDirectory.StartsWith($artifactsDirectory + [System.IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase))
    {
        throw "Refusing to clean a publish directory outside the artifacts directory: $resolvedPublishDirectory"
    }

    Remove-Item -LiteralPath $resolvedPublishDirectory -Recurse -Force
}

New-Item -ItemType Directory -Path $artifactsDirectory -Force | Out-Null
$publishArguments = @(
    '-o'
    $publishDirectory
)

if ($Version)
{
    $publishArguments += "-p:Version=$Version"
}

dotnet publish $appProjectPath '-p:PublishProfile=Portable-win-x64' @publishArguments
if ($LASTEXITCODE -ne 0)
{
    throw "Desktop publish failed with exit code $LASTEXITCODE."
}

$cliPublishArguments = @(
    '-c', 'Release'
    '-r', 'win-x64'
    '--self-contained', 'false'
    '-p:PublishSingleFile=true'
    '-p:IncludeNativeLibrariesForSelfExtract=true'
    '-p:DebugType=embedded'
    '-p:SatelliteResourceLanguages=en'
)
dotnet publish $cliProjectPath @cliPublishArguments @publishArguments
if ($LASTEXITCODE -ne 0)
{
    throw "CLI publish failed with exit code $LASTEXITCODE."
}

Copy-Item -LiteralPath $licensePath -Destination (Join-Path $publishDirectory 'LICENSE')
Copy-Item -LiteralPath $noticesPath -Destination (Join-Path $publishDirectory 'THIRD-PARTY-NOTICES.txt')
Compress-Archive -LiteralPath $publishDirectory -DestinationPath $archivePath -CompressionLevel Optimal -Force
Write-Output "Portable package created: $archivePath"
