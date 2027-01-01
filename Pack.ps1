#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$AppProfile,
    [Parameter(Mandatory)][string]$Payload,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9A-F]{64}$')][string]$SourceSha256,
    [string]$Baseline,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$BaselineSha256,
    [string]$Cache,
    [string]$LocalArchive,
    [ValidatePattern('^v[1-9][0-9]*$')][string]$SetupTag,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ReleaseSha256,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$EngineSha256,
    [ValidatePattern('^[0-9a-fA-F]{40}$')][string]$SigningThumbprint,
    [ValidateSet('CurrentUser','LocalMachine')][string]$SigningStore='CurrentUser',
    [string]$TimestampServer,
    [string]$Repository='oktay-du/SharedSetup'
)
$ErrorActionPreference='Stop'
if([bool]$SigningThumbprint -ne [bool]$TimestampServer){throw 'Both signing identity and timestamp URL required'}
if([bool]$Baseline -ne [bool]$BaselineSha256){throw 'Both inventory and trusted SHA-256 are required'}
if($Baseline -and (Get-FileHash -LiteralPath $Baseline).Hash -ne $BaselineSha256){throw 'Inventory digest mismatch'}
$outputFile=[IO.Path]::GetFullPath($Output)
if([IO.Path]::GetExtension($outputFile) -ne '.exe'){throw 'Expected .exe'}
$lock="$outputFile.lock.json"
$params=@{Repository=$Repository}
foreach($key in 'SetupTag','EngineSha256','ReleaseSha256','LocalArchive','Cache'){
    if($PSBoundParameters.ContainsKey($key)){$params[$key]=$PSBoundParameters[$key]}
}
if(Test-Path -LiteralPath $lock){$params.PreviousLock=$lock}
$resolved=& "$PSScriptRoot\Resolve.ps1" @params
$app=Get-Content -LiteralPath $AppProfile -Raw | ConvertFrom-Json
$tmp="$outputFile.$([guid]::NewGuid()).exe"
try{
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
    if(Test-Path -LiteralPath $lock){
        $previous=Get-Content -LiteralPath $lock -Raw | ConvertFrom-Json
        if($previous.appId -cne $app.Id){throw 'App ID changed'}
        if([version]$previous.appVersion -gt [version]$app.Version){throw 'App version regression'}
        if($previous.appVersion -ceq $app.Version){
            $revision=[int]$previous.buildRevision
            if([int]$info.buildRevision -lt $revision){throw 'Build revision regression'}
            if($previous.payloadDigest -ne $info.payloadDigest -and [int]$info.buildRevision -le $revision){
                throw 'Increase BuildRevision or the app version for changed payload bytes'
            }
        }
    }
    $info | Add-Member -NotePropertyMembers @{releaseDigest=$resolved.releaseDigest;appId=$app.Id;appVersion=$app.Version;appSourceDigest=$SourceSha256;repository=$Repository}
    $info | ConvertTo-Json | Set-Content -LiteralPath "$tmp.lock.json" -Encoding utf8NoBOM
    [IO.File]::Move($tmp,$outputFile,$true)
    [IO.File]::Move("$tmp.lock.json",$lock,$true)
    if($SigningThumbprint){
        & "$PSScriptRoot\Sign-Installer.ps1" -Installer $outputFile -Store $SigningStore -Thumbprint $SigningThumbprint -TimestampServer $TimestampServer | Out-Null
        Get-Content -LiteralPath ([IO.Path]::ChangeExtension($outputFile,'signed.exe')+'.lock.json') -Raw | ConvertFrom-Json
    }else{$info}

}finally{
    [IO.File]::Delete($tmp)
    [IO.File]::Delete("$tmp.lock.json")
}
