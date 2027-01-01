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
function Pack-Test([string]$Version){
    @{Id=$testId;Name=$testId;Folder=$testId;Version=$Version;Entry='demo.exe';Licenses=@('LICENSE');Preserve=@('preferences.ini');AllowMove=$true}|ConvertTo-Json|Set-Content $appProfile
    $Version|Set-Content "$source\demo.exe"
    Invoke-Check $Engine @('--pack',$appProfile,$source,$exe)
}
try{
    [void][IO.Directory]::CreateDirectory($source)
    'example'|Set-Content "$source\LICENSE"
    'default'|Set-Content "$source\preferences.ini"
    Pack-Test '1.0.0'
    Invoke-Check $exe @('--ui-check')
    Apply-Check update $root 1
    Invoke-Check $exe @('--apply','install',$root,'--confirm') 1
    Invoke-Check $exe @('--plan','install',$root)
    Expect (!(Test-Path $root))
    Apply-Check install
    $v1=$exe
    $exe=Join-Path $folder 'next.exe'
    'custom'|Set-Content "$root\preferences.ini"
    'external'|Set-Content "$root\my.txt"
    Pack-Test '1.0.1'
    Apply-Check update $other 1
    $hold=[IO.File]::Open("$root\demo.exe",'Open','Read','None')
    try{Apply-Check update $root 1}finally{$hold.Dispose()}
    Apply-Check update
    Expect ((Get-Content "$root\demo.exe") -eq '1.0.1')
    Expect ((Get-Content "$root\preferences.ini") -eq 'custom')
    Apply-Check rollback
    Expect ((Get-Content "$root\demo.exe") -eq '1.0.0')
    Apply-Check update
    'local'|Set-Content "$root\demo.exe"
    Apply-Check repair $root 1
    Apply-Check uninstall
    Expect ((Get-Content "$root\demo.exe") -eq 'local')
    Expect ((Get-Content "$root\my.txt") -eq 'external')
    Expect ((Get-Content "$root\preferences.ini") -eq 'custom')
    Apply-Check rollback
    Apply-Check uninstall
    $bad=Join-Path $folder 'bad.exe'
    Copy-Item $exe $bad
    $stream=[IO.File]::OpenWrite($bad)
    try{$stream.SetLength($stream.Length-1)}finally{$stream.Dispose()}
    Invoke-Check $bad @('--info',"$folder\invalid.json") 1
    # Previously an empty directory from an old uninstall blocked the next install.
    $root=Join-Path $folder 'fresh-empty'
    $exe=Join-Path $folder 'empty-fixture.exe'
    [void][IO.Directory]::CreateDirectory("$root\preexisting\empty")
    [void][IO.Directory]::CreateDirectory("$source\app\internal")
    [IO.File]::Delete("$source\preferences.ini")
    'demo' | Set-Content "$source\app\internal\main.txt"
    Pack-Test '2.0.0'
    Apply-Check install
    Expect (Test-Path -LiteralPath "$root\app\internal\main.txt")
    Apply-Check uninstall
    Expect (!(Test-Path -LiteralPath "$root\app"))
    Expect (Test-Path -LiteralPath "$root\preexisting\empty")
    Apply-Check install
    Apply-Check uninstall
    'PASS reused empty target, owned directory pruning and second install'
    'PASS install, license gate, update, wrong root, lock, rollback, protected files, uninstall, corruption'
}finally{
    $env:SHAREDSETUP_REPORT=$before
    if((Split-Path $folder -Leaf) -ceq $testId){Remove-Item -LiteralPath $folder -Recurse -Force}
    if((Split-Path $state -Leaf) -ceq $testId -and (Test-Path -LiteralPath $state)){Remove-Item -LiteralPath $state -Recurse -Force}
}
