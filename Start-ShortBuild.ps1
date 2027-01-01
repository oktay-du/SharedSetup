#Requires -Version 7.2
[CmdletBinding()]
param([switch]$Check,[switch]$Cuda,[string]$BuildFile,[string[]]$ExtraDirectory=@())
$ErrorActionPreference='Stop'
$before=$env:Path
$prev=$env:SHAREDSETUP_VCVARS
$oldBuild=$env:SHAREDSETUP_BUILD_FILE
if($BuildFile){
    if($Check -or ![IO.Path]::IsPathFullyQualified($BuildFile) -or $BuildFile -match '[%!"\r\n]' -or [IO.Path]::GetExtension($BuildFile) -notin '.cmd','.bat' -or !(Test-Path -LiteralPath $BuildFile -PathType Leaf)){throw 'Specify a trusted absolute .cmd or .bat file without -Check.'}
}
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$system=[Environment]::SystemDirectory
$win=Split-Path $system
$program=[Environment]::GetFolderPath('ProgramFiles')
$vc=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$vc){throw 'Visual Studio C++ x64 tools not found.'}
$bat=Join-Path $vc 'VC\Auxiliary\Build\vcvars64.bat'
if(!(Test-Path -LiteralPath $bat -PathType Leaf)){throw 'Missing vcvars64.bat'}
$dirs=[Collections.Generic.List[string]]::new()
function Add-BuildDirectory([string]$Folder,[switch]$Required){
    if(!$Folder -or ![IO.Path]::IsPathFullyQualified($Folder) -or $Folder -match '[;"\r\n%]' -or !(Test-Path -LiteralPath $Folder -PathType Container)){
        if($Required){throw "Invalid build directory $Folder"}
        return
    }
    $item=[IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Folder))
    if($item -notin $dirs){$dirs.Add($item)}
}
foreach($p in $system,$win,"$system\Wbem","$system\WindowsPowerShell\v1.0",$PSHOME,"$program\dotnet","$program\Git\cmd","$program\Go\bin"){Add-BuildDirectory $p}
foreach($var in 'CUDA_PATH','CUDNN_PATH'){
    $value=[Environment]::GetEnvironmentVariable($var)
    if(!$value){$value=[Environment]::GetEnvironmentVariable($var,'User')??[Environment]::GetEnvironmentVariable($var,'Machine')}
    if($value){Add-BuildDirectory "$value\bin";Add-BuildDirectory "$value\bin\x64"}
}
foreach($name in 'python.exe','nvcc.exe','ninja.exe','cmake.exe','go.exe','git.exe','cargo.exe','nuget.exe'){
    $match=Get-Command $name -CommandType Application -ErrorAction SilentlyContinue|Select-Object -First 1
    if($match -and ([IO.Path]::GetDirectoryName($match.Path)) -notlike '*\WindowsApps'){Add-BuildDirectory ([IO.Path]::GetDirectoryName($match.Path))}
}
foreach($p in $ExtraDirectory){Add-BuildDirectory $p -Required}
try{
    $env:Path=$dirs -join ';'
    if($env:Path.Length -gt 5591){throw 'Build PATH still too long. Reduce custom directories.'}
    $env:SHAREDSETUP_VCVARS=$bat
    Write-Output "Build PATH $($before.Length) -> $($env:Path.Length)"
    $line='call "%SHAREDSETUP_VCVARS%" && where.exe cl.exe && where.exe msbuild.exe'
    if($Cuda){$line+=' && where.exe nvcc.exe'}
    if($BuildFile){
        $env:SHAREDSETUP_BUILD_FILE=$BuildFile
        $line+=' && call "%SHAREDSETUP_BUILD_FILE%"'
    }
    if($Check -or $BuildFile){& "$system\cmd.exe" /d /c $line}
    else{& "$system\cmd.exe" /d /k $line}
    if($LASTEXITCODE){throw "Developer shell failed ($LASTEXITCODE)"}
}finally{
    $env:Path=$before
    $env:SHAREDSETUP_VCVARS=$prev
    $env:SHAREDSETUP_BUILD_FILE=$oldBuild
}
