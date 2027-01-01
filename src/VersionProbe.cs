using System.Diagnostics;
using System.Text.RegularExpressions;

namespace SharedSetup;

// Explicit opt-in only. Never run arbitrary PATH tools from an elevated installer.
static class VersionProbe
{
    internal record Result(string Command,string Target,string? Actual,string State);
    internal static readonly Dictionary<string,string> Extra=new(Safe.Eq){
        ["go.exe"]="1.28rc1",["nuget.exe"]="8.0.1.101",["cargo.exe"]="1.101.0",
        ["rustc.exe"]="1.101.0",["javac.exe"]="25.0.5.1"
    };
    static string? Probe(string file){
        string name=Path.GetFileName(file).ToLowerInvariant();
        string[] args=name switch{
            "go.exe"=>["version"],"nuget.exe"=>["help"],"7z.exe"=>["i"],
            "ffmpeg.exe" or "ffprobe.exe" =>["-version"],"exiftool.exe"=>["-ver"],
            "python.exe"=>["-I","-S","--version"],
            "pwsh.exe"=>["-NoLogo","-NoProfile","-NonInteractive","-Command","$PSVersionTable.PSVersion.ToString()"],
            "nvcc.exe"=>["--version"],"fzf.exe" or "rg.exe" or "aria2c.exe" or "deno.exe" or "cmake.exe" or
            "gh.exe" or "magick.exe" or "git.exe" or "blender.exe" or "rustup.exe" or "rustc.exe" or "cargo.exe" or
            "pnpm.exe" or "uv.exe" or "fd.exe" or "starship.exe" or "yt-dlp.exe" or "node.exe" or "jq.exe" or "yq.exe" or
            "ninja.exe" or "bat.exe" or "zoxide.exe" or "pandoc.exe" or "zstd.exe" or "dotnet.exe" or "javac.exe"=>["--version"],
            _=>[]
        };
        if(args.Length==0)return null;
        var info=new ProcessStartInfo(file){WorkingDirectory=Environment.SystemDirectory,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true};
        foreach(var arg in args)info.ArgumentList.Add(arg);
        info.Environment["PATH"]=BuildInventory.Current();
        info.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";
        info.Environment["DOTNET_NOLOGO"]="1";
        try{
            using var p=Process.Start(info);
            if(p==null)return null;
            p.StandardInput.Close();
            var a=p.StandardOutput.ReadToEndAsync();var b=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(10000)){p.Kill(true);return null;}
            if(!Task.WaitAll([a,b],2000)||p.ExitCode!=0)return null;
            string output=a.Result+"\n"+b.Result;
            var pattern=name switch{
                "nvcc.exe"=>@"\brelease (\d+\.\d+)",
                "go.exe"=>@"\bgo([0-9.]+(?:rc\d+)?)\s",
                "git.exe"=>@"\bversion ([0-9.]+)\.windows\.(\d+)",
                "magick.exe"=>@"ImageMagick ([0-9.]+)-(\d+)",
                _=>@"(\d+(?:\.\d+){1,3})"
            };
            var m=Regex.Match(output,pattern);
            return m.Success?string.Join(".",m.Groups.Cast<Group>().Skip(1).Select(g=>g.Value)):null;
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception){return null;}
    }
    internal static Result[] Check(){
        Safe.Check(!PathMaintenance.Admin,"Run version checks without administrator rights.");
        var files=BuildInventory.Live("").ToDictionary(x=>x.Command,Safe.Eq);
        var rules=DependencyBaseline.Rules;
        var targets=rules.Where(x=>x.File!=null).ToDictionary(x=>x.File!,x=>x.Target,Safe.Eq);
        targets.Add("ffprobe.exe",targets["ffmpeg.exe"]);
        targets.Add("dotnet.exe",rules.Single(r=>r.Id=="Microsoft.DotNet.SDK.11").Target);
        foreach(var p in Extra)targets.Add(p.Key,p.Value);
        return targets.Select(kv=>{
            var t=files.GetValueOrDefault(kv.Key);
            var expected=kv.Key=="pwsh.exe"?Version.Parse(kv.Value).ToString(3):kv.Value;
            bool desktop=kv.Key is "obsidian.cmd" or "readest.cmd";
            string? found=t?.InPath==true&&!desktop?Probe(t.Path):null;
            if(desktop){
                var exe=BuildInventory.Locations(kv.Key).FirstOrDefault(File.Exists);
                if(exe!=null){
                    try{found=DependencyBaseline.CleanVersion(FileVersionInfo.GetVersionInfo(exe).ProductVersion);}
                    catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){}
                }
            }
            return new Result(kv.Key,expected,found,t==null||t.Matches==0?"Missing":!t.InPath?"PATH":
                string.IsNullOrEmpty(found)?"Verify":desktop?(found==expected||found==expected+".0"?"File":"Different"):found==expected?"Match":"Different");
        }).ToArray();
    }
}
