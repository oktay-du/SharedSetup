#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9][A-Za-z0-9_-]{0,30}$')][string]$Device,
    [ValidateSet('Primary','Test','Worker')][string]$Role='Worker',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$LegacyMap
)
$ErrorActionPreference='Stop'
$root=Join-Path $env:LOCALAPPDATA 'SharedSetup\v1'
$private=@()
$public=@()
if($LegacyMap){$map=Get-Content -LiteralPath $LegacyMap -Raw|ConvertFrom-Json -AsHashtable}
foreach($id in 'suite','multitunneldl','mining-fleet','dna','llm','phi'){
    $state=Join-Path $root "$id\state.json"
    if(!(Test-Path -LiteralPath $state -PathType Leaf)){continue}
    $s=Get-Content -LiteralPath $state -Raw|ConvertFrom-Json -AsHashtable
    $app=$s.Bundle.App
    if($app.Id -cne $id -or $app.Version -notmatch '^\d+\.\d+\.\d+$' -or
       $s.Bundle.Engine -notmatch '^[A-Fa-f0-9]{64}$'){throw "Unexpected receipt for $id"}
    $folder=[IO.Path]::GetFullPath($s.Root)
    $entry=[IO.Path]::GetFullPath([IO.Path]::Combine($folder,$app.Entry))
    if($folder -notmatch '^[a-zA-Z]:\\' -or ![IO.Path]::IsPathFullyQualified($s.Root) -or
       !$entry.StartsWith($folder+'\',[StringComparison]::OrdinalIgnoreCase) -or
       [IO.Path]::GetExtension($entry) -ine '.exe'){throw "Unsafe entry for $id"}
    $ok=(Test-Path -LiteralPath $entry -PathType Leaf) -and (Get-FileHash -LiteralPath $entry).Hash -eq $s.Bundle.Files[$app.Entry]
    $public+=[ordered]@{app=$id;version=$app.Version;entryVerified=$ok;engineDigest=$s.Bundle.Engine}
    $private+=[ordered]@{app=$id;root=$folder;entry=$entry;legacy=if($LegacyMap){$map[$id]}else{$null};receipt=$state}
}
$dir=[IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($OutputDirectory)).FullName
# Only capabilities may be exchanged. Private paths are kept in a separate file.
$capabilities=[ordered]@{schema=1;device=$Device;role=$Role;observedUtc=[datetime]::UtcNow.ToString('o');products=$public}
$private|ConvertTo-Json -Depth 6 -AsArray |Set-Content -LiteralPath "$dir\$Device.private.json" -Encoding utf8NoBOM
$capabilities|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$dir\$Device.capabilities.json" -Encoding utf8NoBOM
if($public.Count -ne 6 -or @($public|Where-Object {!$_.entryVerified}).Count){throw "Incomplete device inventory $Device"}
"Verified six product entries on $Device"
