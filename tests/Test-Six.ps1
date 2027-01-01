#Requires -Version 7.2
param([string]$Fixtures,[switch]$RepeatOnly,[string]$Engine="$PSScriptRoot\..\dist\SharedSetup.exe")
$ErrorActionPreference='Stop'
$Engine=(Resolve-Path -LiteralPath $Engine).Path
$work=Join-Path ([IO.Path]::GetTempPath()) ('SharedSetup-tests-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
function Invoke-PlanTest([string]$Exe,[string[]]$Params,[bool]$Reject=$false){
    if($Params[0] -notin '--plan','--ui-check','--pack','--capabilities','--info'){throw 'Not a planning operation'}
    $start=[Diagnostics.ProcessStartInfo]::new($Exe)
    $start.UseShellExecute=$false
    $start.WindowStyle='Hidden'
    $log=Join-Path $work 'log.txt'
    [IO.File]::Delete($log)
    $start.Environment['SHAREDSETUP_REPORT']=$log
    foreach($arg in $Params){$start.ArgumentList.Add($arg)}
    $job=[Diagnostics.Process]::Start($start)
    if(!$job.WaitForExit(180000)){throw 'Test timeout'}
    $msg=if(Test-Path -LiteralPath $log){[IO.File]::ReadAllText($log)}
    if(($job.ExitCode -ne 0) -ne $Reject){throw "Unexpected result $Params $msg"}
    if($Reject -and !$msg){throw 'Expected diagnostic'}
}
try{
    $local=[Environment]::GetFolderPath('LocalApplicationData')
    if(!$Fixtures){
        # A unique synthetic product keeps this separate from every real app receipt.
        $id='test-retry-'+[guid]::NewGuid().ToString('N')
        $dir=Join-Path $work 'demo'
        [void][IO.Directory]::CreateDirectory($dir)
        'Example' | Set-Content "$dir\example.exe"
        'License' | Set-Content "$dir\LICENSE"
        $exe="$work\retry.exe"
        $app=@{Id=$id;Name=$id;Folder=$id;Version='1.0.0';BuildRevision=1;Entry='example.exe';Preserve=@();Licenses=@('LICENSE')}
        $app | ConvertTo-Json | Set-Content "$work\retry.json"
        Invoke-PlanTest $Engine @('--pack',"$work\retry.json",$dir,$exe)
        Invoke-PlanTest $exe @('--info',"$work\meta.json")
        $bundle=Get-Content "$work\meta.json" -Raw | ConvertFrom-Json -AsHashtable
        $receipt=Join-Path $local "SharedSetup\v1\$id"
        $state=Join-Path $receipt state.json
        $before=(Get-FileHash "$dir\example.exe").Hash
        [void](New-Item -ItemType Directory -Path $receipt -ErrorAction Stop)
        try{
            @{Bundle=$bundle;Root=$dir;Desktop=$false;Menu=$false;PathAdded=$false;Maintenance=(Join-Path $receipt (('A'*64)+'.exe'))} |
                ConvertTo-Json -Depth 30 | Set-Content -LiteralPath $state -Encoding utf8NoBOM
            $stateDigest=(Get-FileHash $state).Hash
            $start=[Diagnostics.ProcessStartInfo]::new($exe)
            $start.UseShellExecute=$false
            $start.WindowStyle='Hidden'
            $start.RedirectStandardInput=$true
            $start.RedirectStandardOutput=$true
            $start.ArgumentList.Add('--setup-mcp')
            $child=[Diagnostics.Process]::Start($start)
            $reply=$child.StandardOutput.ReadToEndAsync()
            $child.StandardInput.WriteLine('{"id":1,"jsonrpc":"2.0","method":"tools/call","params":{"name":"setup_plan","arguments":{}}}')
            $child.StandardInput.WriteLine('{"id":2,"jsonrpc":"2.0","method":"tools/call","params":{"name":"setup_update","arguments":{}}}')
            $child.StandardInput.Close()
            if(!$child.WaitForExit(60000)){ $child.Kill(); throw 'MCP planning timeout' }
            $rows=@($reply.Result.Trim() -split '\r?\n')
            if($child.ExitCode -ne 0 -or $rows.Count -ne 2){throw "Unexpected MCP reply $rows"}
            foreach($row in $rows){
                $response=($row|ConvertFrom-Json).result
                if($response.isError -or $response.content[0].text -notmatch 'already registered'){throw "Unexpected MCP result $row"}
            }
            if((Get-FileHash $state).Hash -ne $stateDigest -or @(Get-ChildItem -LiteralPath $receipt -Force).Count -ne 1 -or
                (Get-FileHash "$dir\example.exe").Hash -ne $before){throw 'MCP changed the registration or executable'}
            Write-Output 'Repeated MCP plan and update OK'
        }finally{
            [IO.File]::Delete($state)
            [IO.Directory]::Delete($receipt)
        }
        if($RepeatOnly){return}
    }
    foreach($id in 'llm','phi','mining-fleet','multitunneldl','suite','dna'){
        if(Test-Path -LiteralPath "$local\SharedSetup\v1\$id\state.json"){throw "Existing receipt for $id. Run on a clean test account."}
        $exe="$work\$id.exe"
        $profile="$work\app.json"
        if($Fixtures){
            $dir=(Resolve-Path -LiteralPath (Join-Path $Fixtures $id)).Path
            $app=Get-Content "$dir\profile.json" -Raw|ConvertFrom-Json
            $original=$app.Id
            $app.Id=$id
            $app | Add-Member -NotePropertyName BuildRevision -NotePropertyValue 1 -Force
            $app|ConvertTo-Json -Depth 15|Set-Content $profile
            $baseline="$work\origins.json"
            ([IO.File]::ReadAllText("$dir\origins.json")).Replace($original,$id)|Set-Content $baseline
            Invoke-PlanTest $Engine @('--pack',$profile,"$dir\new",$exe,$baseline,(Get-FileHash $baseline).Hash)
            Invoke-PlanTest $exe @('--plan','update',"$dir\previous")
            Invoke-PlanTest $exe @('--plan','adopt',"$dir\new")
        }else{
            $dir="$work\payload"
            [void][IO.Directory]::CreateDirectory($dir)
            if($id -eq 'multitunneldl'){
                [void][IO.Directory]::CreateDirectory("$dir\dist\Windows")
                'demo'|Set-Content "$dir\dist\Windows\demo.dat"
            }
            $spec=(Get-Content "$PSScriptRoot/../catalog/apps.json" -Raw | ConvertFrom-Json -AsHashtable)[$id]
            foreach($part in @($spec.Entry,$spec.Cli)+@($spec.RequiredFiles)){
                $file=Join-Path $dir $part
                [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
                'Example' | Set-Content -LiteralPath $file
            }
            'License text'|Set-Content "$dir\LICENSE"
            $app=@{Id=$id;Name="Test $id";Folder=($spec.InstallFolder ?? "Demo-$id");Version='1.0.0';BuildRevision=1;Entry=$spec.Entry;Preserve=@('Profiles');Licenses=@('LICENSE')}
            if($id -eq 'suite'){
                if($app.Folder -cne 'AI-Suite'){throw 'Expected the dedicated AI Suite folder'}
                $legacy=$app.Clone()
                $legacy.Folder='C:\AI'
                $legacy|ConvertTo-Json|Set-Content $profile
                Invoke-PlanTest $Engine @('--pack',$profile,$dir,$exe) $true
                if((Get-Content "$work\log.txt" -Raw) -notmatch 'Unexpected program folder for suite' -or
                    (Test-Path -LiteralPath $exe)){throw 'The shared AI folder was not rejected cleanly'}
            }
            $app|ConvertTo-Json|Set-Content $profile
            Invoke-PlanTest $Engine @('--pack',$profile,$dir,$exe)
            Invoke-PlanTest $exe @('--plan','adopt',$dir)
            if($id -eq 'multitunneldl'){
                [void][IO.Directory]::CreateDirectory("$dir\Windows")
                'custom'|Set-Content "$dir\Windows\web.config"
                Invoke-PlanTest $exe @('--plan','adopt',$dir) $true
                if((Get-Content "$work\log.txt" -Raw) -notmatch 'Legacy Windows/web.config' -or
                    (Get-Content "$dir\Windows\web.config") -cne 'custom'){throw 'Legacy conflict handling failed'}
                [IO.File]::Delete("$dir\Windows\web.config")
            }
        }
        Invoke-PlanTest $exe @('--plan','install',"$work\empty")
        Invoke-PlanTest $exe @('--plan','update',"$work\empty") $true
        Invoke-PlanTest $exe @('--ui-check')
        Invoke-PlanTest $exe @('--capabilities',"$work\status.json")
        $json=[IO.File]::ReadAllText("$work\status.json")
        $s=($json|ConvertFrom-Json).sharedSetupV3
        if($json -match '\\' -or $s.appId -cne $id -or $s.schema -ne 3 -or $s.verified -ne $false -or !$s.roles.Count){throw 'Capability mismatch'}
        $lock=Get-Content "$exe.lock.json" -Raw|ConvertFrom-Json
        if($lock.buildRevision -ne 1 -or $lock.setupVersion -cne 'v5' -or (Get-FileHash $exe).Hash -ne $lock.installerDigest){throw 'Invalid lock'}
        if(!$Fixtures -and $id -eq 'llm'){
            # Windows can hold the image mapping briefly after the child exits.
            # Only retry a sharing violation, never a failed integrity assertion.
            $stream=$null
            for($attempt=0;$attempt -lt 21;$attempt++){
                try{
                    $stream=[IO.File]::Open($exe,'Open','ReadWrite')
                    break
                }catch [System.IO.IOException]{
                    if(($_.Exception.GetBaseException().HResult -band 0xffff) -ne 32 -or $attempt -eq 20){throw}
                    Start-Sleep -Milliseconds 150
                }
            }
            try{
                $stream.Position=$stream.Length-60
                $b=$stream.ReadByte()
                $stream.Position--
                $stream.WriteByte($b -bxor 1)
            }finally{$stream.Dispose()}
            Invoke-PlanTest $exe @('--info',"$work\corrupt.json") $true
            if((Get-Content "$work\log.txt" -Raw) -notmatch 'checksum mismatch'){throw 'Checksum was not checked'}
        }
        Write-Output "$id OK $($s.roles -join ',') $($s.approval)"
        [IO.File]::Delete($exe)
    }
}finally{
    $actual=(Resolve-Path -LiteralPath $work).Path
    if($actual -eq $work -and [IO.Path]::GetFileName($actual) -match '^SharedSetup-tests-[0-9a-f]{32}$' -and [IO.Directory]::GetParent($actual).FullName -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())){
        Remove-Item -LiteralPath $actual -Recurse -Force
    }
}
