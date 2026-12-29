#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$AppProfile,
    [Parameter(Mandatory)][string]$Payload,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9A-F]{64}$')][string]$SourceSha256,
    [string]$Baseline,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$BaselineSha256,
    [ValidatePattern('^v[1-9][0-9]*$')][string]$SetupTag,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ReleaseSha256,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$EngineSha256,
    [string]$Repository='oktay-du/SharedSetup'
)
$ErrorActionPreference='Stop'
if([bool]$Baseline -ne [bool]$BaselineSha256){throw 'Both inventory and trusted SHA-256 are required'}
if($Baseline -and (Get-FileHash -LiteralPath $Baseline).Hash -ne $BaselineSha256){throw 'Inventory digest mismatch'}
$outputFile=[IO.Path]::GetFullPath($Output)
if([IO.Path]::GetExtension($outputFile) -ne '.exe'){throw 'Expected .exe'}
$lock="$outputFile.lock.json"
$params=@{Repository=$Repository}
foreach($key in 'SetupTag','EngineSha256','ReleaseSha256'){
    if($PSBoundParameters.ContainsKey($key)){$params[$key]=$PSBoundParameters[$key]}
}
if(Test-Path -LiteralPath $lock){$params.PreviousLock=$lock}
$resolved=& "$PSScriptRoot\Resolve.ps1" @params
$app=Get-Content -LiteralPath $AppProfile -Raw | ConvertFrom-Json
$tmp="$outputFile.$([guid]::NewGuid()).exe"
$start=[Diagnostics.ProcessStartInfo]::new($resolved.engine)
$start.UseShellExecute=$false
$start.ArgumentList.Add('--pack')
$start.ArgumentList.Add((Resolve-Path -LiteralPath $AppProfile).Path)
$start.ArgumentList.Add((Resolve-Path -LiteralPath $Payload).Path)
$start.ArgumentList.Add($tmp)
if($Baseline){
    $start.ArgumentList.Add((Resolve-Path -LiteralPath $Baseline).Path)
    $start.ArgumentList.Add($BaselineSha256)
}
$job=[Diagnostics.Process]::Start($start)
$job.WaitForExit()
if($job.ExitCode -ne 0){throw 'Packing failed'}
$info=Get-Content -LiteralPath "$tmp.lock.json" -Raw | ConvertFrom-Json
if($info.setupVersion -cne $resolved.setupVersion -or $info.setupDigest -ne $resolved.setupDigest -or $info.installerDigest -ne (Get-FileHash -LiteralPath $tmp).Hash){throw 'Build mismatch'}
$info | Add-Member -NotePropertyMembers @{releaseDigest=$resolved.releaseDigest;appId=$app.Id;appVersion=$app.Version;appSourceDigest=$SourceSha256;repository=$Repository}
$info | ConvertTo-Json | Set-Content -LiteralPath "$tmp.lock.json" -Encoding utf8NoBOM
[IO.File]::Move($tmp,$outputFile,$true)
[IO.File]::Move("$tmp.lock.json",$lock,$true)
$info
