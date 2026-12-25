param(
    [string]$Dotnet = "$env:ProgramFiles\dotnet\dotnet.exe",
    [string]$OcrDirectory = '',
    [string]$DictionaryPath = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path -LiteralPath $Dotnet -PathType Leaf)) { throw "dotnet.exe not found: $Dotnet" }
$Dotnet = (Resolve-Path -LiteralPath $Dotnet).Path
$dotnetRoot = Split-Path -Parent $Dotnet
$packageName = 'WordGlance-portable-win-x64-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
$dist = Join-Path $root 'dist'
$package = Join-Path $dist $packageName
New-Item -ItemType Directory -Path $package | Out-Null

# Use the installed private runtime instead of fetching RID runtime packs.
# The published apphost searches ONLY the folder-relative Runtime directory.
$core = Get-ChildItem -LiteralPath (Join-Path $dotnetRoot 'shared\Microsoft.NETCore.App') -Directory |
    Where-Object { $_.Name -match '^10\.0\.\d+$' } | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (-not $core) { throw '.NET 10 runtime not installed.' }
$version = $core.Name
$desktop = Join-Path $dotnetRoot "shared\Microsoft.WindowsDesktop.App\$version"
$fxr = Join-Path $dotnetRoot "host\fxr\$version"
if (!(Test-Path -LiteralPath $desktop) -or !(Test-Path -LiteralPath $fxr)) { throw "Matching Windows Desktop runtime and hostfxr $version are required." }
Write-Host "Publishing x64 WordGlance with private runtime $version..."
& $Dotnet publish (Join-Path $root 'src\WordGlance\WordGlance.csproj') -c Release --no-restore --self-contained false `
    -p:PlatformTarget=x64 -p:AppHostDotNetSearch=AppRelative -p:AppHostRelativeDotNet=Runtime `
    -p:UseSharedCompilation=false -o $package
if ($LASTEXITCODE -ne 0) { throw 'Application publish failed. Run dotnet restore first if needed.' }

$runtime = Join-Path $package 'Runtime'
foreach ($path in @('host\fxr', 'shared\Microsoft.NETCore.App', 'shared\Microsoft.WindowsDesktop.App')) {
    New-Item -ItemType Directory -Path (Join-Path $runtime $path) -Force | Out-Null
}
Copy-Item -LiteralPath $fxr -Destination (Join-Path $runtime 'host\fxr') -Recurse
Copy-Item -LiteralPath $core.FullName -Destination (Join-Path $runtime 'shared\Microsoft.NETCore.App') -Recurse
Copy-Item -LiteralPath $desktop -Destination (Join-Path $runtime 'shared\Microsoft.WindowsDesktop.App') -Recurse
foreach ($name in @('dotnet.exe', 'LICENSE.txt', 'ThirdPartyNotices.txt')) {
    Copy-Item -LiteralPath (Join-Path $dotnetRoot $name) -Destination $runtime
}
New-Item -ItemType File -Path (Join-Path $package 'portable.flag') | Out-Null
if (Test-Path -LiteralPath (Join-Path $root 'LICENSE')) { Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $package }
if ($DictionaryPath) {
    Copy-Item -LiteralPath (Resolve-Path -LiteralPath $DictionaryPath).Path -Destination (Join-Path $package 'Data\lexicon.db')
    'Local user-provided ECDICT data; not cleared for public redistribution. Source: https://github.com/skywind3000/ECDICT' | Set-Content -LiteralPath (Join-Path $package 'Data\DICTIONARY-NOTICE.txt') -Encoding UTF8
}
if ($OcrDirectory) {
    $src = (Resolve-Path -LiteralPath $OcrDirectory).Path
    $ocr = Join-Path $package 'Ocr'
    New-Item -ItemType Directory -Path (Join-Path $ocr 'tessdata') -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $src 'tesseract.exe') -Destination $ocr
    Get-ChildItem -LiteralPath $src -Filter '*.dll' -File | Copy-Item -Destination $ocr
    Copy-Item -LiteralPath (Join-Path $src 'tessdata\eng.traineddata') -Destination (Join-Path $ocr 'tessdata')
    if (Test-Path -LiteralPath (Join-Path $src 'doc')) { Copy-Item -LiteralPath (Join-Path $src 'doc') -Destination $ocr -Recurse }
    $recognized = & (Join-Path $ocr 'tesseract.exe') (Join-Path $root 'tests\ocr-sample.png') stdout -l eng --tessdata-dir (Join-Path $ocr 'tessdata') --psm 6
    if ($LASTEXITCODE -ne 0 -or (($recognized -join ' ') -notmatch 'latency')) { throw 'Bundled OCR smoke test failed.' }
    Write-Host 'Bundled OCR smoke test passed.'
}

@'
WordGlance 便携版 (Windows x64)
解压整个目录，双击 WordGlance.exe。不要只复制 exe。
内置 .NET Desktop Runtime，不需要目标电脑安装 .NET SDK/Runtime。
如果此包包含 Ocr 目录，已附带本地 Tesseract 和英语模型；否则可在软件设置中指定 Tesseract。
如果 Data 中没有 lexicon.db，请在程序中导入自己的 ECDICT CSV。
Alt+Q 划词，Alt+W 截图 OCR。右下角托盘可重新打开设置或退出。
个人配置、导入词库和自定义词条保存在 UserData 中；可以备份该目录。
API Key 由本机 Windows 用户加密，换电脑需重新填写；本包不包含原电脑的 API Key 或个人配置。
包含本地词库/OCR 的包仅作个人使用测试，公开发布前须核对所有数据和组件再分发许可。
'@ | Set-Content -LiteralPath (Join-Path $package 'README-便携版.txt') -Encoding UTF8

# Assert that the apphost starts up using private runtime and opens the included dictionary.
$trace = Join-Path $dist ($packageName + '-host-trace.txt')
$oldTrace = $env:DOTNET_HOST_TRACE; $oldFile = $env:DOTNET_HOST_TRACEFILE
try {
    $env:DOTNET_HOST_TRACE = '1'; $env:DOTNET_HOST_TRACEFILE = $trace
    $process = Start-Process -FilePath (Join-Path $package 'WordGlance.exe') -ArgumentList '--self-check' -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "Portable self check failed (exit $($process.ExitCode))." }
    if (!(Test-Path -LiteralPath $trace) -or !(Select-String -LiteralPath $trace -SimpleMatch (Join-Path $runtime 'host\fxr') -Quiet)) {
        throw 'Apphost did not prove use of the private runtime. Inspect host trace.'
    }
} finally { $env:DOTNET_HOST_TRACE = $oldTrace; $env:DOTNET_HOST_TRACEFILE = $oldFile }

$zip = Join-Path $dist ($packageName + '.zip')
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($package, $zip, [IO.Compression.CompressionLevel]::Fastest, $true)
Write-Host "Portable package: $package"
Write-Host "ZIP: $zip"
