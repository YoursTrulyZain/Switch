param([Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)
$ErrorActionPreference='Stop'
if($env:GITHUB_REPOSITORY -cne 'YoursTrulyZain/Switch' -or $env:GITHUB_REF -notin @('refs/heads/main','refs/heads/codex/twitch-drops') -or !$env:GH_TOKEN){
    throw 'Publish from a Switch release branch using GitHub Actions.'
}
$lab=$env:GITHUB_REF -eq 'refs/heads/codex/twitch-drops'
$app=if($lab){'Switch.DropsLab'}else{'Switch'}
$prefix=if($lab){'lab-v'}else{'v'}
$versionTag="$prefix$Version"
$commit=$env:GITHUB_SHA
$zip=Get-Item "cache/portable/$app-Windows-x64.zip"
$digest='sha256:'+(Get-FileHash $zip.FullName).Hash.ToLowerInvariant()
$api="https://api.github.com/repos/$env:GITHUB_REPOSITORY/releases"
$headers=@{Authorization="Bearer $env:GH_TOKEN";Accept='application/vnd.github+json'}
$last=git tag --merged HEAD --list "$prefix*" --sort=-version:refname | Select-Object -First 1
$changes=if($last){git log --first-parent --format="- %s" "$last..HEAD"}else{
    '- Integrated title bar with fullscreen, minimize, maximize and close controls.'
    '- In-app updates with download verification, release notes and restart on confirmation.'
    if($lab){'- Experimental Twitch companion with Drops tracking, signed-in chat and channel points.'}
}
$body=@"
## What's new

$($changes -join [Environment]::NewLine)

## Installation

Extract $($zip.Name) and run $app.exe. Requires the x64 .NET 10 Desktop Runtime and Microsoft Edge WebView2.

Built from $commit

SHA-256

    $($digest.Substring(7))
"@
$payload=@{tag_name=$versionTag;target_commitish=$commit;name="$app v$Version";body=$body;draft=$true;prerelease=$lab} | ConvertTo-Json
$draft=Invoke-RestMethod -Uri "$($api)?per_page=100" -Headers $headers | ForEach-Object {$_} |
    Where-Object {$_.draft -and $_.tag_name -ceq $versionTag -and $_.target_commitish -eq $commit} | Select-Object -First 1
if(!$draft){
    $draft=Invoke-RestMethod -Uri $api -Headers $headers -Method Post -ContentType 'application/json' -Body $payload
}
if(!$draft.draft -or $draft.target_commitish -ne $commit){throw 'Unexpected release target'}
$asset=$draft.assets | Where-Object name -eq $zip.Name
if(!$asset){
    $url="https://uploads.github.com/repos/$env:GITHUB_REPOSITORY/releases/$($draft.id)/assets?name=$($zip.Name)"
    $asset=Invoke-RestMethod -Method Post -Uri $url -Headers $headers -ContentType 'application/zip' -InFile $zip.FullName -TimeoutSec 360
}
if($asset.digest -ne $digest -or $asset.size -ne $zip.Length -or $asset.state -ne 'uploaded'){
    throw 'Release left in draft because the uploaded asset did not match the package.'
}
$publish=@{draft=$false;prerelease=$lab;make_latest=if($lab){'false'}else{'true'}} | ConvertTo-Json
$result=Invoke-RestMethod -Uri "$api/$($draft.id)" -Method Patch -Headers $headers -ContentType 'application/json' -Body $publish
if($result.draft -or $result.prerelease -ne $lab -or $result.tag_name -cne $versionTag){throw 'Release failed to publish'}
"Published [$versionTag]($($result.html_url))" >> $env:GITHUB_STEP_SUMMARY
