#Requires -Version 7.2
param([string]$Engine="$PSScriptRoot\dist\SharedSetup.exe")
$ErrorActionPreference='Stop'
$testId="check-"+[guid]::NewGuid().ToString('N')
$folder=Join-Path ([IO.Path]::GetTempPath()) $testId
$appProfile=Join-Path $folder 'app.json'
$source=Join-Path $folder 'payload'
$root=Join-Path $folder 'Test Ü 你好'
$other=Join-Path $folder 'Moved'
$state=Join-Path $env:LOCALAPPDATA "SharedSetup\v1\$testId"
$exe=Join-Path $folder 'installer.exe'
$before=$env:SHAREDSETUP_REPORT
$env:SHAREDSETUP_REPORT=Join-Path $folder 'result.txt'
function Invoke-Check([string]$ExePath,[string[]]$Arguments,[int]$Expected=0){
    $start=[Diagnostics.ProcessStartInfo]::new($ExePath)
    $start.UseShellExecute=$false
    foreach($a in $Arguments){$start.ArgumentList.Add($a)}
    $p=[Diagnostics.Process]::Start($start)
    if(!$p.WaitForExit(90000)){throw 'Timeout'}
    if($p.ExitCode -ne $Expected){throw "$Arguments failed. $(Get-Content $env:SHAREDSETUP_REPORT -ErrorAction Ignore)"}
}
function Apply-Check([string]$Verb,[string]$Target=$root,[int]$Expected=0){
    Invoke-Check $exe @('--apply',$Verb,$Target,'--confirm','--accept','--remove-program','--no-links','--no-path') $Expected
}
function Expect([bool]$Success){if(!$Success){throw 'Unexpected file state'}}
function Make-Profile([string]$Version){
    @{Id=$testId;Name=$testId;Folder=$testId;Version=$Version;Entry='demo.exe';Licenses=@('LICENSE');Preserve=@('Profiles','user.ini')} |
        ConvertTo-Json | Set-Content -LiteralPath $appProfile
}
$origin=Join-Path $folder 'verified'
$inventory=Join-Path $folder 'base.json'
try {
    [void][IO.Directory]::CreateDirectory($origin)
    Make-Profile '1.0.0'
    'before'|Set-Content "$origin\demo.exe"
    'old'|Set-Content "$origin\obsolete.dll"
    'default'|Set-Content "$origin\user.ini"
    'demo'|Set-Content "$origin\LICENSE"
    Invoke-Check $Engine @('--inventory',$appProfile,$origin,$inventory)
    $pin=(Get-FileHash $inventory).Hash
    [void][IO.Directory]::CreateDirectory($source)
    Make-Profile '1.0.1'
    'after'|Set-Content "$source\demo.exe"
    'demo'|Set-Content "$source\LICENSE"
    'new default'|Set-Content "$source\user.ini"
    'fresh'|Set-Content "$source\new.dll"
    Invoke-Check $Engine @('--pack',$appProfile,$source,$exe,$inventory,('0'*64)) 1
    Expect (!(Test-Path $exe))
    Invoke-Check $Engine @('--pack',$appProfile,$source,$exe,$inventory,$pin)
    Invoke-Check $exe @('--ui-check')
    Copy-Item $origin $root -Recurse
    [void][IO.Directory]::CreateDirectory("$root\Profiles\Ü")
    'custom'|Set-Content "$root\user.ini"
    'active'|Set-Content "$root\Profiles\Ü\app.json"
    'data'|Set-Content "$root\local.doc"
    'edited'|Set-Content "$root\obsolete.dll"
    Apply-Check update $root 1
    Expect ((Get-Content "$root\demo.exe") -eq 'before')
    'old'|Set-Content "$root\obsolete.dll"
    Invoke-Check $exe @('--plan','update',$root,'--no-links','--no-path')
    Expect (!(Test-Path "$state\state.json"))
    Apply-Check update
    Expect ((Get-Content "$root\demo.exe") -eq 'after')
    Expect ((Get-Content "$root\user.ini") -eq 'custom')
    Expect (!(Test-Path "$root\obsolete.dll"))
    Expect ((Get-Content "$root\Profiles\Ü\app.json") -eq 'active')
    Expect ((Get-Content "$root\local.doc") -eq 'data')
    Apply-Check rollback
    Expect (!(Test-Path "$state\state.json"))
    Expect ((Get-Content "$root\demo.exe") -eq 'before')
    Expect ((Get-Content "$root\obsolete.dll") -eq 'old')
    Expect (!(Test-Path "$root\new.dll"))
    Expect ((Get-Content "$root\user.ini") -eq 'custom')
    Apply-Check update
    Invoke-Check $exe @('--plan','integrate',$root,'--links','--no-links') 1
    Apply-Check uninstall
    Expect ((Get-Content "$root\Profiles\Ü\app.json") -eq 'active')
    Expect ((Get-Content "$root\user.ini") -eq 'custom')
    'PASS inventory, tamper gate, migration, data, rollback, CLI conflict, uninstall'
}finally{
    $env:SHAREDSETUP_REPORT=$before
    if((Split-Path $folder -Leaf) -ceq $testId){Remove-Item -LiteralPath $folder -Recurse -Force}
    if((Split-Path $state -Leaf) -ceq $testId -and (Test-Path -LiteralPath $state)){Remove-Item -LiteralPath $state -Recurse -Force}
}
