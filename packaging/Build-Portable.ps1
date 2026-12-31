param([Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
$lab=$env:GITHUB_REF_NAME -eq 'codex/twitch-drops'
$app=if($lab){'Switch.DropsLab'}else{'Switch'}
$channel=if($lab){'lab'}else{'stable'}
$out=Join-Path (Resolve-Path .).Path "cache/portable/$app"
$zip="$out-Windows-x64.zip"
if(Test-Path $out){throw "Use a clean packaging directory. $out already exists."}
./build.ps1 -Version $Version -Output $out
if(!(Test-Path "$out/$app.exe")){throw 'Wrong build for this release channel'}
[System.IO.Compression.ZipFile]::CreateFromDirectory($out,$zip,[System.IO.Compression.CompressionLevel]::Fastest,$true)
dotnet run --project tests/updates/Updates.csproj "-p:UpdateChannel=$channel" -- $zip
if($LASTEXITCODE){throw 'Update verification failed'}
Get-FileHash $zip
