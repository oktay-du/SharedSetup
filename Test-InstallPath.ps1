#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Position=0)][string]$Bin,
    [ValidateRange(0,32000)][int]$LongestRelativeFile=0,
    [switch]$Json,
    [switch]$Strict
)
$ErrorActionPreference='Stop'
function Get-DirectoryKey([string]$Item) {
    $value=[Environment]::ExpandEnvironmentVariables($Item.Trim().Trim('"'))
    if(![IO.Path]::IsPathFullyQualified($value)){return}
    [IO.Path]::TrimEndingDirectorySeparator($value)
}
$machine=[Environment]::GetEnvironmentVariable('Path','Machine')
$user=[Environment]::GetEnvironmentVariable('Path','User')
$merged=(@($machine,$user)|Where-Object {$_}) -join ';'
$unique=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$duplicates=0
foreach($item in $merged.Split(';')){
    $key=Get-DirectoryKey $item
    if($key -and !$unique.Add($key)){$duplicates++}
}
$after=$merged.Length
$fileLength=$null
$exists=$false
if($Bin){
    $folder=Get-DirectoryKey $Bin
    if(!$folder -or $folder -match '[;%"\r\n]'){throw 'Supply one absolute directory without semicolons.'}
    $folder=[IO.Path]::GetFullPath($folder)
    $exists=$unique.Contains($folder)
    if(!$exists){$after+=$folder.Length+[int]($after -gt 0)}
    if($LongestRelativeFile){$fileLength=$folder.Length+[int](!$folder.EndsWith('\'))+$LongestRelativeFile}
}
$state=if($after -gt 8180){'LIMIT'}elseif($after -gt 5591 -or $fileLength -ge 260){'WARNING'}else{'OK'}
$result=[ordered]@{
    Status=$state
    CurrentLength=$merged.Length
    ProjectedLength=$after
    AlreadyPresent=$exists
    DuplicateEntries=$duplicates
    BuildReserveAfterSet=8180-$after
    LongestFilePath=$fileLength
}
if($Json){$result | ConvertTo-Json -Compress}else{[pscustomobject]$result}
if($Strict -and $state -ne 'OK'){throw 'Shorten the proposed path, skip PATH registration or use a scoped build shell.'}
