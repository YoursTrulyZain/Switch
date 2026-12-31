$ErrorActionPreference='Stop'
$prefix=if($env:GITHUB_REF_NAME -eq 'codex/twitch-drops'){'lab-v'}else{'v'}
$tags=git tag --list "$prefix*"
if($LASTEXITCODE){throw 'Could not read tags'}
$last=$tags | Where-Object {$_ -match "^$prefix\d+\.\d+\.\d+$"} |
    ForEach-Object {[version]$_.Substring($prefix.Length)} | Sort-Object -Descending | Select-Object -First 1
$project=[xml](Get-Content "$PSScriptRoot/../src/Switch.csproj" -Raw)
$floor=[version]$project.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
if(!$last){return $floor.ToString(3)}
$covered=git tag --contains HEAD --list "$prefix$last"
if($LASTEXITCODE){throw 'Could not compare release history'}
if($covered){return}
if($floor -gt $last){return $floor.ToString(3)}
if($last.Build -ge 65534){throw 'Increase minor version in src/Switch.csproj'}
"$($last.Major).$($last.Minor).$($last.Build + 1)"
