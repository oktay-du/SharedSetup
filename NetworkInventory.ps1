$ErrorActionPreference='Stop'
$root=Join-Path $env:LOCALAPPDATA 'SharedSetup\Network'
$catalog=Get-Content "$PSScriptRoot\ArtCraft.json" -Raw|ConvertFrom-Json
$cached=@{}
if(Test-Path "$PSScriptRoot\catalog.json"){
 foreach($hint in (Get-Content "$PSScriptRoot\catalog.json" -Raw|ConvertFrom-Json)){$cached[$hint.id]=$hint}
}
$launcher="$env:LOCALAPPDATA\ArtCraft Launcher\installed.json"
$installed=if(Test-Path $launcher){(Get-Content $launcher -Raw|ConvertFrom-Json -AsHashtable).releases}else{@{}}
$locations=@("$env:ProgramFiles","$env:LOCALAPPDATA\Programs","$env:ProgramFiles\ArtCraft","$env:LOCALAPPDATA\Programs\ArtCraft-Addons","$env:APPDATA",'C:\AI\apps','C:\AI','C:\Tools','C:\Program Files (x86)')
$locations+=@("$env:LOCALAPPDATA\Unsloth Studio (Desktop)","$env:LOCALAPPDATA\Programs\ComfyUI")
$paths=foreach($loc in $locations){
 if(Test-Path -LiteralPath $loc){
 Get-ChildItem -LiteralPath $loc -Directory -ErrorAction SilentlyContinue|Where-Object {!($_.Attributes -band [IO.FileAttributes]::ReparsePoint)}|ForEach-Object {$_.FullName}
 }}
$paths+=@(Get-ChildItem "$env:ProgramFiles\Blender Foundation\*","$env:LOCALAPPDATA\Programs\ArtCraft-Addons\*\*" -Directory -ErrorAction SilentlyContinue|ForEach-Object FullName)
$lookup=@{}
foreach($dir in (@($paths)+@($locations[-2..-1]) + @("$env:LOCALAPPDATA\Programs\Comfy Desktop","$env:LOCALAPPDATA\Programs\LM Studio","$env:LOCALAPPDATA\Programs\OMP Studio","$env:LOCALAPPDATA\Obsidian","$env:APPDATA\Obsidian"))){
 foreach($f in (Get-ChildItem -LiteralPath $dir -File -Filter '*.exe' -ErrorAction SilentlyContinue)){
    if(!$lookup.ContainsKey($f.Name)){$lookup[$f.Name]=@()}
    $lookup[$f.Name]+=$f.FullName
 }}
$reg=@{}
foreach($r in 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall','HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall','HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall'){
 Get-ItemProperty "$r\*" -ErrorAction SilentlyContinue|Where-Object DisplayName|ForEach-Object {
  $reg[$_.DisplayName]=$_.DisplayVersion
  if($_.DisplayName -eq 'Blender' -and $_.InstallLocation){$reg[$_.InstallLocation.TrimEnd('\')]=$_.DisplayVersion}
  if($_.DisplayIcon -match '^"?([A-Za-z]:\\[^"]+?\.exe)"?(?:,\d+)?$' -and [io.file]::Exists($Matches[1])){
   $name=Split-Path $Matches[1] -Leaf
   if(!$lookup.ContainsKey($name)){$lookup[$name]=@($Matches[1])}
  }
 }}
$seen=@{}
function Show-Binary($group,$label,$file,$package){
 $found=$false
 foreach($path in $lookup[$file]){
   if($path -notmatch '^[A-Za-z]:\\' -or !(Test-Path -LiteralPath $path -PathType Leaf)){continue}
   $found=$true
   if($seen.ContainsKey($path)){continue}
   $seen[$path]=1
   if($reg[(Split-Path $path -Parent)]){$package=$reg[(Split-Path $path -Parent)]}
   $v=[Diagnostics.FileVersionInfo]::GetVersionInfo($path)
   $version=if($v.ProductVersion){$v.ProductVersion}elseif($v.FileVersion){$v.FileVersion}else{$package}
   if(!$version -or $version -eq '0.0.0.0'){$version=$package}
   if(!$package -and $reg[$label]){$package=$reg[$label]}
   [ordered]@{Group=$group;Name=$label;Version="$version";Path=$path;Package="$package";State='OK'}
 }
 if(!$found){[ordered]@{Group=$group;Name=$label;Version='';Path='';Package="$package";State=if($package){'Registered'}else{'Unknown'}}}
}
$items=@(
 Show-Binary 'ArtCraft' 'ArtCraft Launcher' 'artcraft-launcher.exe' $reg['ArtCraft Launcher']
 Show-Binary 'ArtCraft' 'Craft AI MCP' 'craft-ai-mcp.exe' $reg['ArtCraft Launcher']
 foreach($a in $catalog){
  $v=if($installed[$a.id]){$installed[$a.id].version}else{$reg[$a.name]}
  if(!$v -and $cached[$a.id] -and $a.id -in 'loopcraft','boxcraft','stencilcraft','notecraft'){$v=([regex]::Match($cached[$a.id].asset.url,'/download/v([^/]+)/')).Groups[1].Value}
  Show-Binary 'ArtCraft' $a.name "$($a.binary).exe" $v
  Show-Binary 'CLI' "$($a.name) CLI" "$($a.binary)-cli.exe" $v
 }
 Show-Binary 'Community' 'Unsloth Studio' 'unsloth-studio.exe' $reg['Unsloth']
 foreach($n in 'Blender','Obsidian','Readest','Kiwix','Kiwix-desktop','Comfy Desktop','ComfyUI','Unsloth','OMP Studio','Open WebUI','LM Studio','Krita','Inkscape','FreeCAD','Godot','GIMP','OBS64','Audacity','KiCad','UniGetUI','Kiri','Zotero','Ollama','Jan','VLC','Calibre','Msty','Logseq','Joplin','VSCodium','Code','ArtCraft'){
   Show-Binary 'Community' $n "$n.exe" $reg[$n]
 }
 foreach($n in 'git','python','py','pip','dotnet','node','llama-server','ffmpeg','nvidia-smi','winget','pwsh','cargo','go','cmake','pandoc','uniget'){
  $cmd=Get-Command "$n.exe" -CommandType Application -ErrorAction SilentlyContinue|Select-Object -First 1
  if($cmd){$lookup["$n.exe"]=@($cmd.Source)}
  Show-Binary 'Tool' $n "$n.exe" ''
 }
)
$temp="$root\inventory-$PID.tmp"
[io.file]::WriteAllText($temp,($items|ConvertTo-Json -Compress),[Text.UTF8Encoding]::new($false))
[io.file]::Move($temp,"$root\inventory.json",$true)
