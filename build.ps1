param([ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version="1.0.0",[string]$Output="Switch")
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force cache, "$Output/deps" | Out-Null
$artifacts = @(
    @('streamlink/windows-builds','8.6.3-1','streamlink-8.6.3-1-py315-x86_64.zip','3b1f1470d4b135080a8107ca2917379ca3ff5acadbcdc215568b79eea1450497'),
    @('shinchiro/mpv-winbuild-cmake','20261210','mpv-x86_64-20261210-git-afd386480c.7z','f91b579ecbbf620c7dcd4de100e5a79589fb5ea224e9d2e95c78c792d5eea63a'),
    @('yt-dlp/yt-dlp','2026.12.12','yt-dlp.exe','4ecf269cf8d492df9a1e5c8b52658a2b531bb18cb7739045229707fa3d8c76b6')
)
foreach ($item in $artifacts) {
    $repo,$toolVersion,$name,$digest = $item
    $file = Join-Path cache $name
    if (!(Test-Path $file)) {
        curl.exe -fLsS --retry 2 -o $file "https://github.com/$repo/releases/download/$toolVersion/$name"
        if ($LASTEXITCODE) { throw "Download failed for $name" }
    }
    if ((Get-FileHash $file).Hash -ne $digest) { throw "SHA256 mismatch for $file" }
    if ($name.EndsWith('.exe')) { Copy-Item $file "$Output/deps" -Force }
    else {
        tar.exe -xf $file -C "$Output/deps"
        if ($LASTEXITCODE) { throw "Extraction failed for $name" }
    }
}
dotnet publish src/Switch.csproj -c Release -o $Output "-p:Version=$Version"
if ($LASTEXITCODE) { throw 'Compilation failed' }
Copy-Item README.md $Output -Force
Write-Output "Published to $Output"
