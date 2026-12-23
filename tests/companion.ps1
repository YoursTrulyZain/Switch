# Compile the production windows in a disposable test host. Use a fresh signed-out
# profile and generated native video instead of any existing Twitch account.
param([switch]$Background,[ValidatePattern('^[a-zA-Z0-9_]{1,25}$')][string]$Channel='lofigirl')
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
$dir=New-Item -ItemType Directory -Path cache/companion-probe -Force
Copy-Item -Path src/*.cs,src/Switch.csproj,src/Switch.ico,src/uBOL.zip -Destination $dir
Copy-Item -Path src/ui -Destination $dir -Recurse -Force
$program=(Get-Content "$dir/Program.cs" -Raw).Replace('SwitchDropsTestProfile','Probe-'+[guid]::NewGuid()).Replace('Path.Combine(AppContext.BaseDirectory,"deps")','Path.GetFullPath(@"Switch\deps")').Replace('Path.Combine(AppContext.BaseDirectory,"..","cache",i==0?', 'Path.Combine("cache",i==0?')
Set-Content "$dir/Program.cs" $program
if($Background){
    # Simulate only the local signed-in signal in this disposable test copy.
    # Check real signed-out detection first. The live page remains signed out.
    (Get-Content "$dir/Background.cs" -Raw).Replace('loggedOut=signed==false?', 'if(Automatic && current=="watch")signed=true; loggedOut=signed==false?') | Set-Content "$dir/Background.cs"
    Copy-Item tests/inventory.cs.txt "$dir/InventoryFixture.cs"
    (Get-Content "$dir/Inventory.cs" -Raw).Replace('page.Navigate(url);','InventoryFixture(page,url);page.Navigate(url);') | Set-Content "$dir/Inventory.cs"
    (Get-Content "$dir/CompanionMonitor.cs" -Raw).Replace('TickCount64+90000','TickCount64+1000') | Set-Content "$dir/CompanionMonitor.cs"
    Copy-Item tests/background.cs.txt "$dir/ControlsTest.cs"
}else{Set-Content "$dir/InventoryFixture.cs" "";Copy-Item tests/companion.cs.txt "$dir/ControlsTest.cs"}
dotnet publish "$dir/Switch.csproj" -p:NuGetAudit=false -o "$dir/out" --ignore-failed-sources
if($LASTEXITCODE){throw "Probe build failed"}
Set-Content "$dir/out/test.log" ''
$p=Start-Process "$dir/out/Switch.DropsLab.exe" -WindowStyle Hidden -PassThru -ArgumentList @('--controls-test',$Channel)
if(!$p.WaitForExit(65000)){throw 'Companion test timeout'}
$lines=Get-Content "$dir/out/test.log" -Tail 15
$lines
if($lines[-1] -notmatch 'PASS companion'){throw 'Check companion log'}
