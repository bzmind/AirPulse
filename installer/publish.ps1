# Publish a verified installer before retiring the previous public release.
# Requires a pushed main branch and a GitHub token with Contents write access.
param([Parameter(Mandatory)][string]$Token)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
$api='https://api.github.com/repos/bzmind/AirPulse'
$headers=@{Authorization="Bearer $Token";Accept='application/vnd.github+json';'User-Agent'='AirPulse-release'}
$commit=git rev-parse HEAD
if(!$commit -or (Invoke-RestMethod "$api/commits/main" -Headers $headers).sha -ne $commit -or (git status --porcelain)){
    throw 'Publish from a clean checkout of the current main commit.'
}
$file=Get-Item dist/AirPulse-Setup.exe
$version=(Select-String '^AppVersion=(\d+\.\d+\.\d+)$' installer/AirPulse.iss).Matches.Groups[1].Value
if(!$version -or (Get-Item dist/AirPulse.exe).VersionInfo.FileVersion -ne "$version.0" -or
   $file.LastWriteTimeUtc -lt (Get-Item dist/AirPulse.exe).LastWriteTimeUtc){throw 'Rebuild the installer first.'}
$hash=(Get-FileHash $file.FullName).Hash
$previous=@(Invoke-RestMethod "$api/releases?per_page=100" -Headers $headers | ForEach-Object {$_} | Where-Object {!$_.draft})
if($previous.Count -gt 1){throw 'Unexpected release history.'}
if($previous.Count -and ($previous[0].tag_name -notmatch '^v\d+\.\d+\.\d+$' -or
    [version]$previous[0].tag_name.Substring(1) -ge [version]$version)){throw 'Expected an older release.'}
$payload=@{tag_name="v$version";target_commitish=$commit;name="AirPulse $version";draft=$true;
    body="Download AirPulse-Setup.exe for Windows 11 x64. [Setup instructions](https://github.com/bzmind/AirPulse#setup)"} | ConvertTo-Json
$draft=Invoke-RestMethod "$api/releases" -Headers $headers -Method Post -ContentType application/json -Body $payload
$url="https://uploads.github.com/repos/bzmind/AirPulse/releases/$($draft.id)/assets?name=AirPulse-Setup.exe"
$asset=Invoke-RestMethod $url -Headers $headers -Method Post -ContentType application/octet-stream -InFile $file.FullName
if($asset.state -ne 'uploaded' -or $asset.size -ne $file.Length -or $asset.digest -ne "sha256:$hash"){throw 'Upload verification failed.'}
$null=Invoke-RestMethod "$api/releases/$($draft.id)" -Headers $headers -Method Patch -ContentType application/json -Body '{"draft":false,"make_latest":"true"}'
$latest=Invoke-RestMethod "$api/releases/latest" -Headers $headers
if($latest.id -ne $draft.id -or $latest.assets.Count -ne 1 -or $latest.assets[0].id -ne $asset.id){throw 'Latest release mismatch.'}
$download=".build/verified-$version.exe"
Invoke-WebRequest -Uri $latest.assets[0].browser_download_url -OutFile $download -UseBasicParsing -MaximumRetryCount 3 -RetryIntervalSec 3
if((Get-FileHash $download).Hash -ne $hash){throw 'Public download verification failed.'}
if($previous.Count){
    $old=$previous[0]
    $null=Invoke-RestMethod "$api/releases/$($old.id)" -Method Delete -Headers $headers
}
$latest.html_url
"Verified SHA256 $hash"
