#Requires -Version 7.2
[CmdletBinding()]
param([string]$Engine="$PSScriptRoot\SharedSetup.exe",[Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$EngineSha256,
      [switch]$Preview,[switch]$Gpu)
$ErrorActionPreference='Stop'
if(!$IsWindows -or ![Environment]::Is64BitProcess){throw 'Windows x64 required'}
if(([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Use a non-elevated terminal'}
$Engine=(Resolve-Path -LiteralPath $Engine).Path
if((Get-FileHash -LiteralPath $Engine).Hash -ne $EngineSha256){throw 'Engine hash mismatch'}
function Read-LocalPlan {
    $out=Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()+'.json')
    try{
        $start=[Diagnostics.ProcessStartInfo]::new($Engine)
        $start.UseShellExecute=$false
        $start.ArgumentList.Add('--python-plan')
        $start.ArgumentList.Add($out)
        $p=[Diagnostics.Process]::Start($start)
        if(!$p.WaitForExit(60000) -or $p.ExitCode){throw 'Runtime preflight failed'}
        $plan=Get-Content $out -Raw | ConvertFrom-Json
        if($plan.approval -ne 'approved' -and !($Preview -and $plan.approval -eq 'missing')){throw 'Machine approval missing or invalid'}
        return $plan
    }finally{[IO.File]::Delete($out)}
}
$initial=Read-LocalPlan
$probe=@"
import ctypes, sys, os, struct, hashlib, json
from pathlib import Path
from importlib import metadata
role = sys.argv[1]
spec = json.loads(sys.stdin.read())
entry = spec[role]
def require(condition):
    if not condition: raise RuntimeError("runtime mismatch")
def digest(p):
    with open(p,"rb") as f: return hashlib.file_digest(f,"sha256").hexdigest()
require(sys.version_info[:3]==(3,14,11) and struct.calcsize("P")==8)
require(sys._is_gil_enabled() and sys._jit.is_available() and sys._jit.is_enabled())
buf=ctypes.create_unicode_buffer(32768)
require(0<ctypes.windll.kernel32.GetModuleFileNameW(ctypes.c_void_p(sys.dllhandle),buf,len(buf))<len(buf))
dll=Path(buf.value)
base=Path(spec["base"]["exe"]).parent
require(dll==base/"python314.dll" and digest(dll)==spec["base"]["dll_sha256"])
require(Path(sys.executable)==Path(entry["exe"]) and digest(sys.executable)==entry["sha256"])
require(Path(sys.base_prefix)==base)
root=Path(sys.prefix)
require(root==(base if role=="base" else Path(entry["exe"]).parents[1]))
if role!="base":
    require(digest(root/"pyvenv.cfg")==entry["cfg_sha256"])
    for name in ("torch","unsloth","unsloth_zoo"):
        if name in entry:
            pkg=metadata.distribution(name)
            require(pkg.version==entry[name] and Path(pkg.locate_file("")).resolve()==root/"Lib"/"site-packages")
if sys.argv[2]=="gpu":
    import torch
    require(Path(torch.__file__).resolve().is_relative_to(root/"Lib"/"site-packages"))
    if role!="base":
        require(torch.__version__==entry["torch"] and torch.version.cuda==entry["cuda"])
    a=torch.tensor([1.,2.,3.,4.],device="cuda")
    require(torch.dot(a,a).item()==30)
    print(torch.__version__,torch.version.cuda,"GPU=30")
else: print("CPU")
"@
foreach($role in 'base','ai','training'){
    $current=Read-LocalPlan
    if($current.Pin -cne $initial.Pin -or $current.approval -ne $initial.approval){throw 'Approval changed'}
    $s=[Diagnostics.ProcessStartInfo]::new($initial.PythonApproval.$role.exe)
    $s.UseShellExecute=$false
    $s.WorkingDirectory=Split-Path $s.FileName
    $s.RedirectStandardInput=$true
    $s.RedirectStandardOutput=$true
    $s.RedirectStandardError=$true
    $s.CreateNoWindow=$true
    foreach($name in @($s.Environment.Keys)){
        if($name -match '^(PYTHON|VIRTUAL_ENV|CONDA_|PIP_|TORCH_|CUDA_|HF_|LD_)'){[void]$s.Environment.Remove($name)}
    }
    $s.Environment['PYTHON_JIT']='1'
    $s.Environment['PYTHONUTF8']='1'
    $s.Environment['PATH']="$env:SystemRoot\System32;$env:SystemRoot"
    $mode=if($Gpu){'gpu'}else{'cpu'}
    foreach($a in '-s','-B','-P','-c',$probe,$role,$mode){$s.ArgumentList.Add($a)}
    $job=[Diagnostics.Process]::Start($s)
    $stdout=$job.StandardOutput.ReadToEndAsync()
    $stderr=$job.StandardError.ReadToEndAsync()
    $job.StandardInput.Write(($initial.PythonApproval|ConvertTo-Json -Depth 6 -Compress))
    $job.StandardInput.Close()
    if(!$job.WaitForExit(90000)){$job.Kill($true);throw "Probe timed out ($role)"}
    $after=Read-LocalPlan
    $ok=$job.ExitCode -eq 0 -and $initial.Pin -ceq $after.Pin -and $after.approval -eq $initial.approval
    if(!$ok){throw "Probe failed or approval changed ($role)"}
    [pscustomobject]@{Role=$role;Approval=$initial.approval;Python='3.14.11';GIL=$true;JIT=$true;Probe=$stdout.Result.Trim()}
}
