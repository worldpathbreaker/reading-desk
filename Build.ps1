param([string]$OutputName = 'ReadingDesk.exe')

$ErrorActionPreference = 'Stop'
$build = Join-Path $PSScriptRoot 'build'
$null = New-Item -ItemType Directory -Force $build
$package = Join-Path $build 'webview2.nupkg'
if (!(Test-Path -LiteralPath $package)) {
    $version = '1.0.3967.48'
    $download = "$package.download"
    Invoke-WebRequest -Uri "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg" -UseBasicParsing -OutFile $download
    Move-Item -LiteralPath $download -Destination $package -Force
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($package)
try {
    foreach ($entry in @('lib/net462/Microsoft.Web.WebView2.Core.dll',
                         'lib/net462/Microsoft.Web.WebView2.WinForms.dll',
                         'build/native/x64/WebView2Loader.dll')) {
        $name = Split-Path $entry -Leaf
        [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($entry), (Join-Path $build $name), $true)
    }
} finally {
    $zip.Dispose()
}

$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$core = Join-Path $build 'Microsoft.Web.WebView2.Core.dll'
$forms = Join-Path $build 'Microsoft.Web.WebView2.WinForms.dll'
$loader = Join-Path $build 'WebView2Loader.dll'
$appearance = Join-Path $PSScriptRoot 'ReaderAppearance.js'
$icon = Join-Path $PSScriptRoot 'ReadingDesk.ico'
$exe = Join-Path $PSScriptRoot $OutputName
$arguments = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
    "/out:$exe", "/win32icon:$icon", "/reference:$core", "/reference:$forms",
    '/reference:System.IO.Compression.dll', '/reference:System.IO.Compression.FileSystem.dll',
    "/resource:$core,Microsoft.Web.WebView2.Core.dll", "/resource:$forms,Microsoft.Web.WebView2.WinForms.dll",
    "/resource:$loader,WebView2Loader.dll", "/resource:$appearance,ReaderAppearance.js",
    (Join-Path $PSScriptRoot 'Reader.cs'), (Join-Path $PSScriptRoot 'Books.cs'),
    (Join-Path $PSScriptRoot 'EpubLayout.cs'), (Join-Path $PSScriptRoot 'ReaderTheme.cs'),
    (Join-Path $PSScriptRoot 'ReaderSearch.cs'), (Join-Path $PSScriptRoot 'ReaderSettings.cs'), (Join-Path $PSScriptRoot 'ReaderFonts.cs'), (Join-Path $PSScriptRoot 'ReadingChrome.cs'))
$fontResources = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'assets/fonts') -File |
    Where-Object { $_.Name -match '\.(otf|ttf)\.gz$|-OFL\.txt$' }
foreach ($fontResource in $fontResources) {
    $arguments += "/resource:$($fontResource.FullName),Fonts.$($fontResource.Name)"
}
& (Join-Path $framework 'csc.exe') @arguments
if ($LASTEXITCODE) { throw 'EXE build failed.' }
Get-Item -LiteralPath $exe
