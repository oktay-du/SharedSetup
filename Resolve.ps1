#Requires -Version 7.2
[CmdletBinding()]
param(
    [string]$Repository='oktay-du/SharedSetup',
    [string]$Cache=(Join-Path $env:LOCALAPPDATA 'SharedSetup\build'),
    [string]$LocalArchive,
    [ValidatePattern('^v[1-9][0-9]*$')][string]$SetupTag,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ReleaseSha256,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$EngineSha256,
    [string]$PreviousLock
)
$ErrorActionPreference='Stop'
if($Repository -cnotmatch '^[A-Za-z0-9_-]+/[A-Za-z0-9_.-]+$'){throw 'Invalid repository'}
if($SetupTag -and (!$EngineSha256 -or !$ReleaseSha256)){throw 'Pinned builds require both SHA-256 values'}
if($LocalArchive){
    if($SetupTag -cne 'v4' -or !$ReleaseSha256 -or !$EngineSha256){throw 'Private builds require v4 and both pins'}
    $tag=$SetupTag
    $zip=(Resolve-Path -LiteralPath $LocalArchive).Path
    $sha=(Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant()
}else{
    $selector=if($SetupTag){"tags/$SetupTag"}else{"latest"}
    $release=Invoke-RestMethod "https://api.github.com/repos/$Repository/releases/$selector"
    if($SetupTag -and $SetupTag -cne $release.tag_name){throw 'Unexpected tag'}
    $tag=$release.tag_name
    if($release.draft -or $release.prerelease -or $tag -cnotmatch '^v[1-9][0-9]*$'){throw 'Expected stable release'}
    $asset=@($release.assets | Where-Object name -ceq 'SharedSetup-win-x64.zip')
    if($asset.Count -ne 1 -or $asset[0].digest -cnotmatch '^sha256:[0-9a-f]{64}$'){throw 'Asset digest missing'}
    $sha=$asset[0].digest.Split(':')[1]
}
if($ReleaseSha256 -and $sha -ne $ReleaseSha256){throw 'Unexpected release digest'}
if($PreviousLock){
    $last=Get-Content -LiteralPath $PreviousLock -Raw | ConvertFrom-Json
    if($last.setupVersion -cnotmatch '^v[1-9][0-9]*$' -or [long]$last.setupVersion.Substring(1) -gt [long]$tag.Substring(1)){throw 'Version regression'}
    if($last.setupVersion -eq $tag -and $last.releaseDigest -ne $sha){throw 'Release drift'}
}
$dir=Join-Path $Cache "$tag-$sha"
[void][IO.Directory]::CreateDirectory($dir)
if(!$LocalArchive){$zip=Join-Path $dir 'SharedSetup-win-x64.zip'}
if(!$LocalArchive -and !(Test-Path -LiteralPath $zip)){
    $temp=Join-Path $dir ([guid]::NewGuid().ToString())
    try{
        Invoke-WebRequest "https://github.com/$Repository/releases/download/$tag/SharedSetup-win-x64.zip" -OutFile $temp
        if((Get-FileHash -LiteralPath $temp).Hash -ne $sha){throw 'Digest mismatch'}
        [IO.File]::Move($temp,$zip,$true)
    } finally { [IO.File]::Delete($temp) }
}
if((Get-FileHash -LiteralPath $zip).Hash -ne $sha){throw 'Cache digest mismatch'}
$exe=Join-Path $dir 'SharedSetup.exe'
$archive=[IO.Compression.ZipFile]::OpenRead($zip)
try{
    $entry=$archive.GetEntry('SharedSetup.exe')
    if(!$entry -or $entry.Length -gt 300MB){throw 'Invalid engine'}
    if(@($archive.Entries | Where-Object FullName -ieq 'SharedSetup.exe').Count -ne 1){throw 'Ambiguous engine'}
    $stream=$entry.Open()
    try{$expected=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))}
    finally{$stream.Dispose()}
    if($EngineSha256 -and $expected -ne $EngineSha256){throw 'Unexpected engine digest'}
    if(!(Test-Path -LiteralPath $exe)){
        $part=Join-Path $dir ([guid]::NewGuid().ToString())
        try{
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$part)
            if((Get-FileHash -LiteralPath $part).Hash -ne $expected){throw 'Extraction mismatch'}
            try{[IO.File]::Move($part,$exe)}catch [IO.IOException]{if(!(Test-Path -LiteralPath $exe)){throw}}
        }finally{[IO.File]::Delete($part)}
    }
    if((Get-FileHash -LiteralPath $exe).Hash -ne $expected){throw 'Engine mismatch'}
}finally{$archive.Dispose()}
[pscustomobject]@{setupVersion=$tag;releaseDigest=$sha;engine=$exe;setupDigest=$expected;repository=$Repository}
