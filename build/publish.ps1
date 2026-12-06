# Builds the release Zip: dist\FoG2MedievalJP-v<version>.zip
# Contains the self-contained single-file executable (no .NET installation needed), the manual and all licenses.
param([switch]$SkipTests)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

& (Join-Path $PSScriptRoot 'fetch-fonts.ps1')

# The unit tests live only in the development checkout; the public repository does not contain them.
$tests = 'tests/FoG2MedievalJP.Core.Tests'
if (-not $SkipTests -and (Test-Path $tests)) {
    dotnet test $tests -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'tests failed' }
}

$publish = Join-Path $root 'dist/publish'
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish src/FoG2MedievalJP/FoG2MedievalJP.csproj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -p:GenerateDocumentationFile=false -o $publish --nologo
if ($LASTEXITCODE -ne 0) { throw 'publish failed' }

[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = $props.Project.PropertyGroup.Version
$name = "FoG2MedievalJP-v$version"
$stage = Join-Path $root "dist/$name"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $stage 'licenses') | Out-Null

function Copy-Text([string]$src, [string]$dst) {
    # CRLF + UTF-8 BOM so that Notepad on any Windows version shows it correctly
    $text = (Get-Content $src -Raw -Encoding UTF8) -replace "`r?`n", "`r`n"
    [IO.File]::WriteAllText($dst, $text, (New-Object Text.UTF8Encoding $true))
}

Copy-Item (Join-Path $publish 'FoG2MedievalJP.exe') $stage
Copy-Text 'docs/README_dist.txt' (Join-Path $stage 'README.txt')
Copy-Text 'LICENSE' (Join-Path $stage 'LICENSE.txt')
Copy-Text 'THIRD-PARTY-NOTICES.md' (Join-Path $stage 'THIRD-PARTY-NOTICES.txt')
Copy-Text 'translation/LICENSE.md' (Join-Path $stage 'licenses/translation-LICENSE.md')
Get-ChildItem 'assets/fonts/licenses/*.txt' | ForEach-Object { Copy-Text $_.FullName (Join-Path $stage "licenses/$($_.Name)") }

# .NET licenses (MIT) and third-party notices, taken from the runtime packs that were bundled into the
# executable. (The SDK installation's own LICENSE.txt is a different license and does not apply here.)
$assets = Get-Content 'src/FoG2MedievalJP/obj/project.assets.json' -Raw | ConvertFrom-Json
$pkgRoot = @($assets.packageFolders.PSObject.Properties.Name)[0]
$deps = @($assets.project.frameworks.PSObject.Properties | ForEach-Object { $_.Value.downloadDependencies })
foreach ($spec in @(
        @('Microsoft.NETCore.App.Runtime.win-x64', 'LICENSE.TXT', 'dotnet-runtime-LICENSE.txt'),
        @('Microsoft.NETCore.App.Runtime.win-x64', 'THIRD-PARTY-NOTICES.TXT', 'dotnet-runtime-THIRD-PARTY-NOTICES.txt'),
        @('Microsoft.WindowsDesktop.App.Runtime.win-x64', 'LICENSE', 'dotnet-windowsdesktop-LICENSE.txt'))) {
    $dep = $deps | Where-Object { $_.name -eq $spec[0] } | Select-Object -First 1
    if (-not $dep) { throw "runtime pack $($spec[0]) is not listed in project.assets.json" }
    $ver = $dep.version.Trim('[', ']').Split(',')[0].Trim()
    $src = Join-Path $pkgRoot "$($spec[0].ToLowerInvariant())/$ver/$($spec[1])"
    if (-not (Test-Path $src)) { throw "$src not found" }
    Copy-Text $src (Join-Path $stage "licenses/$($spec[2])")
}

$zip = Join-Path $root "dist/$name.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal
$size = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "created $zip ($size MB)"
Get-FileHash $zip -Algorithm SHA256 | ForEach-Object { Write-Host "SHA256 $($_.Hash)" }
