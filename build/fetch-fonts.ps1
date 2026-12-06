# Downloads the OFL fonts listed in assets/fonts/fonts.json (pinned google/fonts commit)
# into assets/fonts/ and verifies their SHA-256. Existing files with the right hash are kept.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $root 'assets/fonts'
$spec = Get-Content (Join-Path $dir 'fonts.json') -Raw | ConvertFrom-Json
foreach ($f in $spec.fonts) {
    $dest = Join-Path $dir $f.file
    if ((Test-Path $dest) -and ((Get-FileHash $dest -Algorithm SHA256).Hash -eq $f.sha256)) {
        Write-Host "ok        $($f.file)"; continue
    }
    $url = "https://raw.githubusercontent.com/google/fonts/$($spec.commit)/$($f.path)"
    Write-Host "download  $($f.file)"
    Invoke-WebRequest -Uri $url -OutFile "$dest.part" -UseBasicParsing
    $hash = (Get-FileHash "$dest.part" -Algorithm SHA256).Hash
    if ($hash -ne $f.sha256) { Remove-Item "$dest.part"; throw "SHA-256 mismatch for $($f.file): $hash" }
    Move-Item "$dest.part" $dest -Force
}
Write-Host 'fonts ready'
