#Requires -Version 7.2
param([Parameter(Mandatory)][ValidateSet('MSI','ASUS')]$Device,
 [Parameter(Mandatory)][string]$ExpectedHost,
 [string]$Destination,
 [Parameter(Mandatory)][string]$EngineDigest)
$ErrorActionPreference='Stop'
if($env:COMPUTERNAME -ine $ExpectedHost){throw 'Wrong PC'}
$dir=Join-Path $env:LOCALAPPDATA 'SharedSetup\Network'
$exe=Join-Path $dir 'SharedSetup.exe'
if((Get-FileHash $exe).Hash -ne $EngineDigest){throw 'Engine mismatch'}
$pair=Join-Path $dir 'pair.json'
if($Device -eq 'MSI' -and !$Destination){throw 'Peer required'}
$info=[ordered]@{Local=$Device;Host=$ExpectedHost;Peer=if($Device -eq 'MSI'){'ASUS'}else{'MSI'};Destination="$Destination"}
if(Test-Path $pair){
 $previous=Get-Content $pair -Raw|ConvertFrom-Json
 if($previous.Host -ne $ExpectedHost -or $previous.Destination -ne "$Destination"){throw 'Pair already configured'}
}
$info|ConvertTo-Json|Set-Content $pair -Encoding utf8NoBOM
$ws=New-Object -ComObject WScript.Shell
foreach($loc in 'Programs','Startup'){
 $path=Join-Path ([Environment]::GetFolderPath($loc)) 'SharedSetup Network.lnk'
 $link=$ws.CreateShortcut($path)
 if((Test-Path $path) -and $link.TargetPath -ne $exe){throw 'Shortcut exists'}
 $link.TargetPath=$exe
 $link.WorkingDirectory=$dir
 $link.Arguments=if($loc -eq 'Startup'){'--network-agent'}else{'--network'}
 $link.Save()
}
if(Test-Path "$dir\stop.flag"){[io.file]::Delete("$dir\stop.flag")}
if([Environment]::UserInteractive){
 Start-Process $exe -ArgumentList '--network-agent' -WindowStyle Hidden
}else{
 $s=New-Object -ComObject Schedule.Service
 $s.Connect()
 $t=$s.NewTask(0)
 $t.Principal.UserId=[Security.Principal.WindowsIdentity]::GetCurrent().Name
 $t.Principal.LogonType=3
 $t.Settings.DisallowStartIfOnBatteries=$false
 $t.Settings.StopIfGoingOnBatteries=$false
 $t.Settings.ExecutionTimeLimit='PT0S'
 $action=$t.Actions.Create(0)
 $action.Path=$exe
 $action.Arguments='--network-agent'
 $action.WorkingDirectory=$dir
 $n='SharedSetup-V4-Launch-'+[guid]::NewGuid().ToString('N')
 $f=$s.GetFolder('\')
 $reg=$f.RegisterTaskDefinition($n,$t,2,$t.Principal.UserId,$null,3)
 try{
 [void]$reg.Run($null)
 for($i=0;$i -lt 20;$i++){
  if((Get-Process SharedSetup -ErrorAction SilentlyContinue|Where-Object Path -eq $exe)){break}
  Start-Sleep -Milliseconds 400
 }
 }finally{$f.DeleteTask($n,0)}
}
