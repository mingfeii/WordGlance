param(
    [ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$')][string]$Version = '0.1.0',
    [string]$Dotnet = 'dotnet'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$packageName = "WordGlance-v$Version-win-x64"
$package = Join-Path $dist $packageName
$zip = Join-Path $dist "$packageName.zip"
if ((Test-Path -LiteralPath $package) -or (Test-Path -LiteralPath $zip)) { throw 'Release output already exists. Use a clean dist directory.' }
New-Item -ItemType Directory -Path $package | Out-Null

# Official public package: self-contained .NET, no local dictionaries, OCR binaries or personal settings.
& $Dotnet publish (Join-Path $root 'src\WordGlance\WordGlance.csproj') -c Release -r win-x64 --self-contained true `
    -p:Version=$Version -p:DebugType=None -p:DebugSymbols=false -o $package
if ($LASTEXITCODE -ne 0) { throw 'Release publish failed.' }

Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $package
Copy-Item -LiteralPath (Join-Path $root 'RELEASE-START.md') -Destination $package
$dotnetRoot = Split-Path -Parent (Get-Command $Dotnet -ErrorAction Stop).Source
foreach ($name in @('LICENSE.txt', 'ThirdPartyNotices.txt')) {
    $notice = Join-Path $dotnetRoot $name
    if (!(Test-Path -LiteralPath $notice -PathType Leaf)) { throw "Missing .NET distribution notice: $notice" }
    Copy-Item -LiteralPath $notice -Destination (Join-Path $package "DOTNET-$name")
}
New-Item -ItemType File -Path (Join-Path $package 'portable.flag') | Out-Null

foreach ($forbidden in @('Data\lexicon.db', 'Ocr', 'UserData', 'translation.json', 'ecdict.csv')) {
    if (Test-Path -LiteralPath (Join-Path $package $forbidden)) { throw "Unexpected private or third-party file in release: $forbidden" }
}
if (!(Test-Path -LiteralPath (Join-Path $package 'Data\dictionary.json'))) { throw 'Built-in dictionary missing.' }
$process = Start-Process -FilePath (Join-Path $package 'WordGlance.exe') -ArgumentList '--self-check' -WindowStyle Hidden -Wait -PassThru
if ($process.ExitCode -ne 0) { throw "Release smoke test failed: $($process.ExitCode)" }

Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($package, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $packageName.zip" | Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
Write-Host "Created $zip and SHA256 checksum."
