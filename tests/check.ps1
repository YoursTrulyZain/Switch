$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
New-Item -ItemType Directory -Force cache | Out-Null
$sl = (Get-Item Switch/deps/streamlink-*).FullName
& "$sl\Python\python.exe" tests/markers.py
if ($LASTEXITCODE) { throw 'Marker test failed' }
foreach ($pair in @('testsrc2=size=640x360:rate=30|pattern','smptebars=size=320x180:rate=30|backup')) {
    $pattern,$name=$pair.Split('|')
    & "$sl\ffmpeg\ffmpeg.exe" -y -hide_banner -loglevel error -f lavfi -i $pattern -t 18 -c:v mpeg2video -f mpegts "cache/$name.ts"
    if ($LASTEXITCODE) { throw 'Could not generate video' }
}
$count = if(Test-Path Switch/test.log){(Get-Content Switch/test.log).Count}else{0}
$p=Start-Process -WindowStyle Hidden -FilePath .\Switch\Switch.DropsLab.exe -ArgumentList '--fixture-test' -PassThru
if (!$p.WaitForExit(65000)) { throw 'Player timeout' }
$lines=Get-Content Switch/test.log | Select-Object -Skip $count
$lines
if (!($lines -match 'PASS') -or !($lines -match 'Playing 1')) {throw 'Handoff failed'}
if (($lines -match 'Verified pattern 0').Count -lt 2 -or !($lines -match 'Verified pattern 1')) {throw 'Rendered frames failed validation'}
