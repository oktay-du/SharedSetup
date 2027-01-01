#Requires -Version 7.2
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string]$Installer,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{40}$')][string]$Thumbprint,
    [ValidateSet('CurrentUser','LocalMachine')][string]$Store='CurrentUser',
    [Parameter(Mandatory)][ValidatePattern('^https?://')][string]$TimestampServer
)
$ErrorActionPreference='Stop'
$source=(Resolve-Path -LiteralPath $Installer).Path
if([IO.Path]::GetExtension($source) -ine '.exe'){throw 'Expected packed Windows EXE'}
$manifest=Get-Content -LiteralPath "$source.lock.json" -Raw | ConvertFrom-Json
$hash=(Get-FileHash -LiteralPath $source).Hash
if($manifest.setupVersion -cne 'v4' -or $manifest.installerDigest -ne $hash){throw 'Installer lock mismatch'}
$cert=Get-Item -LiteralPath "Cert:\$Store\My\$Thumbprint" -ErrorAction Stop
if(!$cert.HasPrivateKey -or $cert.NotBefore -gt (Get-Date) -or $cert.NotAfter -le (Get-Date) -or
   '1.3.6.1.5.5.7.3.3' -notin @($cert.Extensions | Where-Object {$_ -is [Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension]} | ForEach-Object {$_.EnhancedKeyUsages.Value})){throw 'Valid code signing key required'}
if((Get-AuthenticodeSignature -LiteralPath $source).Status -ne 'NotSigned'){throw 'Expected unsigned input'}
$out=[IO.Path]::ChangeExtension($source,'signed.exe')
if((Test-Path -LiteralPath $out) -or (Test-Path -LiteralPath "$out.lock.json")){throw 'Output exists'}
if(!$PSCmdlet.ShouldProcess($out,'Authenticode SHA256 signing and timestamping')){return}
$tool=Get-ChildItem (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin\*\x64\signtool.exe') |
    Sort-Object {[version]$_.Directory.Parent.Name} -Descending | Select-Object -First 1
if(!$tool -or (Get-AuthenticodeSignature -LiteralPath $tool.FullName).Status -ne 'Valid'){throw 'Signed Windows SDK SignTool required'}
$tmp=$source+'.'+[guid]::NewGuid().ToString('N')+'.exe'
try {
    [IO.File]::Copy($source,$tmp,$false)
    if((Get-FileHash -LiteralPath $tmp).Hash -ne $hash){throw 'Copy failed'}
    $storeArgs=if($Store -eq 'LocalMachine'){'/sm'}else{@()}
    $storeArgs=@($storeArgs)
    & $tool.FullName sign /fd SHA256 /tr $TimestampServer /td SHA256 /sha1 $Thumbprint @storeArgs $tmp
    if($LASTEXITCODE -ne 0){throw 'Signing failed'}
    & $tool.FullName verify /pa /tw $tmp
    if($LASTEXITCODE -ne 0){throw 'Verification failed'}
    $sig=Get-AuthenticodeSignature -LiteralPath $tmp
    if($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Thumbprint -ne $Thumbprint -or !$sig.TimeStamperCertificate){
        throw 'Publisher or timestamp verification failed'
    }
    foreach($item in @($source,$tmp)){
        $pi=[Diagnostics.ProcessStartInfo]::new($item)
        $pi.UseShellExecute=$false
        $pi.CreateNoWindow=$true
        $pi.ArgumentList.Add('--info')
        $pi.ArgumentList.Add("$tmp.bundle")
        $proc=[Diagnostics.Process]::Start($pi)
        if(!$proc.WaitForExit(120000) -or $proc.ExitCode -ne 0){throw 'Bundle check failed'}
        $id=(Get-FileHash -LiteralPath "$tmp.bundle").Hash
        if($item -eq $source){$original=$id}elseif($id -ne $original){throw 'Signed bundle differs'}
        [IO.File]::Delete("$tmp.bundle")
    }
    $manifest.installerDigest=(Get-FileHash -LiteralPath $tmp).Hash
    $manifest | Add-Member -NotePropertyMembers @{unsignedDigest=$hash;signerThumbprint=$Thumbprint;timestampVerified=$true}
    $manifest | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath "$tmp.lock.json" -Encoding utf8NoBOM
    [IO.File]::Move($tmp,$out)
    [IO.File]::Move("$tmp.lock.json","$out.lock.json")
    Get-FileHash -LiteralPath $out
} finally {
    foreach($part in $tmp,"$tmp.bundle","$tmp.lock.json"){if(Test-Path -LiteralPath $part){[IO.File]::Delete($part)}}
}
