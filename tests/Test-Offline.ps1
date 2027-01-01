#Requires -Version 7.2
param([Parameter(Mandatory)][string]$Archive,[Parameter(Mandatory)][string]$EngineSha256,[Parameter(Mandatory)][string]$ReleaseSha256)
$ErrorActionPreference='Stop'
$root=Join-Path ([IO.Path]::GetTempPath()) ('offline-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
function Assert-Rejected([scriptblock]$Operation,[string]$Pattern){
    try{& $Operation|Out-Null}catch{if($_.Exception.Message -match $Pattern){return};throw}
    throw 'Unexpected success'
}
try{
    $file=Join-Path $root 'private.exe'
    $payload=Join-Path $root 'payload'
    [void][IO.Directory]::CreateDirectory($payload)
    foreach($name in 'LICENSE','THIRD_PARTY.md','Editor.exe'){'synthetic'|Set-Content (Join-Path $payload $name)}
    $profile="$PSScriptRoot\..\profile.example.json"
    $opts=@{SetupTag='v5';LocalArchive=$Archive;Cache=$root;EngineSha256=$EngineSha256;ReleaseSha256=$ReleaseSha256}
    $bad=$opts.Clone()
    $bad.EngineSha256='0'*64
    Assert-Rejected {& "$PSScriptRoot\..\Resolve.ps1" @bad} 'Unexpected engine digest'
    $bad=$opts.Clone()
    $bad.ReleaseSha256='0'*64
    Assert-Rejected {& "$PSScriptRoot\..\Resolve.ps1" @bad} 'Unexpected release digest'
    $opts.SourceSha256=(Get-FileHash $profile).Hash
    $opts.AppProfile=$profile
    $build=& "$PSScriptRoot\..\Pack.ps1" @opts -Payload $payload -Output $file
    if($build.setupVersion -cne 'v5'){throw 'Incorrect version'}
    $check=& "$PSScriptRoot\..\CheckBuild.ps1" @opts -Installer $file
    if($check.rebuild){throw "Unexpected rebuild $($check.reasons)"}
    $opts.SourceSha256='0'*64
    $check=& "$PSScriptRoot\..\CheckBuild.ps1" @opts -Installer $file
    if(!$check.rebuild -or $check.reasons -notcontains 'source'){throw 'Source change undetected'}
    'changed'|Set-Content (Join-Path $payload 'Editor.exe')
    Assert-Rejected {& "$PSScriptRoot\..\Pack.ps1" @opts -Payload $payload -Output $file} 'Increase BuildRevision'
    if((Get-FileHash $file).Hash -ne $build.installerDigest){throw 'Rejected package replaced the build'}
    $next=Get-Content $profile -Raw|ConvertFrom-Json
    $next|Add-Member -NotePropertyName BuildRevision -NotePropertyValue 1 -Force
    $opts.AppProfile=Join-Path $root 'new-profile.json'
    $next|ConvertTo-Json -Depth 10|Set-Content $opts.AppProfile
    $new=& "$PSScriptRoot\..\Pack.ps1" @opts -Payload $payload -Output $file
    if($new.buildRevision -ne 1 -or $new.payloadDigest -eq $build.payloadDigest){throw 'Revision not applied'}
    'Offline archive, pins, lock and rebuild detection passed'
}finally{
    $actual=(Resolve-Path -LiteralPath $root).Path
    if($actual -eq $root -and [IO.Path]::GetFileName($actual) -match '^offline-[0-9a-f]{32}$' -and [IO.Directory]::GetParent($actual).FullName -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())){
        Remove-Item -LiteralPath $actual -Recurse -Force
    }
}
