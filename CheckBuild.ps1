#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$AppProfile,
    [Parameter(Mandatory)][string]$SourceSha256,
    [Parameter(Mandatory)][string]$Installer,
    [string]$Baseline,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$BaselineSha256,
    [string]$Cache,
    [string]$LocalArchive,
    [ValidatePattern('^v[1-9][0-9]*$')][string]$SetupTag,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ReleaseSha256,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$EngineSha256,
    [string]$Repository='oktay-du/SharedSetup'
)
$ErrorActionPreference='Stop'
if([bool]$Baseline -ne [bool]$BaselineSha256){throw 'Both inventory and trusted SHA-256 are required'}
if($Baseline -and (Get-FileHash -LiteralPath $Baseline).Hash -ne $BaselineSha256){throw 'Inventory digest mismatch'}
if($SourceSha256 -notmatch '^[0-9a-f]{64}$'){throw 'Source SHA-256 expected'}
$app=Get-Content -LiteralPath $AppProfile -Raw|ConvertFrom-Json
$lock="$Installer.lock.json"
$opts=@{Repository=$Repository}
foreach($key in 'SetupTag','EngineSha256','ReleaseSha256','LocalArchive','Cache'){
    if($PSBoundParameters.ContainsKey($key)){$opts[$key]=$PSBoundParameters[$key]}
}
$reasons=[Collections.Generic.List[string]]::new()
if(Test-Path -LiteralPath $lock){
    $opts.PreviousLock=$lock
    $data=Get-Content -LiteralPath $lock -Raw|ConvertFrom-Json
    if([string]$data.PSObject.Properties['baselineDigest'].Value -ne [string]$BaselineSha256){$reasons.Add('baseline')}
    if($data.appId -cne $app.Id){throw 'App ID changed'}
    if($data.appVersion -cne $app.Version){$reasons.Add('app')}
    if($data.appSourceDigest -ne $SourceSha256){$reasons.Add('source')}
    if($data.profileDigest -ne (Get-FileHash -LiteralPath $AppProfile).Hash){$reasons.Add('profile')}
    if(!(Test-Path -LiteralPath $Installer) -or (Get-FileHash -LiteralPath $Installer).Hash -ne $data.installerDigest){$reasons.Add('installer')}
}else{
    $data=$null
    $reasons.Add('first-build')
}
$choice=& "$PSScriptRoot\Resolve.ps1" @opts
if($data -and ($choice.releaseDigest -ne $data.releaseDigest -or $choice.setupDigest -ne $data.setupDigest -or $choice.setupVersion -ne $data.setupVersion)){
    $reasons.Add('setup')
}
[pscustomobject]@{appId=$app.Id;appVersion=$app.Version;setupVersion=$choice.setupVersion;rebuild=($reasons.Count -gt 0);reasons=$reasons.ToArray()}
