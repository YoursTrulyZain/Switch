$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
if(!(Test-Path cache/pattern.ts)){throw 'Run tests/check.ps1 first to generate media.'}
foreach($test in '--controls-test','--end-test'){
    $count=if(Test-Path Switch/test.log){(Get-Content Switch/test.log).Count}else{0}
    $p=Start-Process -WindowStyle Hidden -FilePath .\Switch\Switch.DropsLab.exe -ArgumentList $test -PassThru
    $children=@()
    $deadline=[DateTime]::UtcNow.AddSeconds(65)
    while(!$p.HasExited -and [DateTime]::UtcNow -lt $deadline){
        Start-Sleep -Milliseconds 800
        if($test -eq '--end-test'){
            $streams=@(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($p.Id) AND Name='mpv.exe'")
            $children+=@($streams | Select-Object -ExpandProperty ProcessId)
            if((Get-Content Switch/test.log -Tail 1) -match 'Stream ended' -and !$p.HasExited){
                "Idle player count $($streams.Count), Switch working set $([math]::Round($p.WorkingSet64/1MB)) MiB"
            }
        }
    }
    $lines=Get-Content Switch/test.log | Select-Object -Skip $count
    $lines
    if(!$p.HasExited -or !($lines -match 'PASS') -or ($lines -match 'FAIL')){throw "$test failed"}
    if($test -eq '--end-test'){
        $unique=@($children | Sort-Object -Unique)
        if($unique.Count -ne 2 -or @(Get-Process -Id $unique -ErrorAction SilentlyContinue).Count){throw 'Expected two test players and no survivors'}
        if(@($lines -match 'Starting Twitch').Count -ne 2){throw 'Unexpected restart'}
    }
}
