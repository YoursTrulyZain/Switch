# Isolated WebView2 integration test. No real ad or control host is contacted.
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$stage = New-Item -ItemType Directory -Force cache/shield-test
Copy-Item src/Shield.cs,src/Switch.csproj,src/Switch.ico,src/uBOL.zip -Destination $stage.FullName
Copy-Item -LiteralPath tests/shield.cs.txt -Destination "$stage/Program.cs"
$profile = Join-Path $stage.FullName ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force "$profile/site" | Out-Null
Set-Content "$profile/site/cover.svg" '<svg xmlns="http://www.w3.org/2000/svg" width="8" height="8"><circle cx="4" cy="4" r="4"/></svg>'
Set-Content "$profile/site/index.html" '<!doctype html><title>Switch filter test</title>'
dotnet build "$stage/Switch.csproj" -p:NuGetAudit=false --ignore-failed-sources
if($LASTEXITCODE){throw 'Could not build shield test'}
foreach($mode in 'first','persist','legacy'){
    $process = Start-Process -FilePath "$stage/bin/Debug/net10.0-windows/Switch.DropsLab.exe" -ArgumentList @("`"$profile`"",$mode) -WindowStyle Hidden -PassThru
    if(!$process.WaitForExit(30000)){throw "Timeout in $mode"}
    Get-Content "$profile/$mode.log"
    if($process.ExitCode){throw "Shield test failed in $mode"}
    Start-Sleep -Milliseconds 1000
}
