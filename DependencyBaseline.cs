using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SharedSetup;

// A build embeds the same reviewed targets for all six profiles.
// Never trust package identifiers or install locations from an imported snapshot.
internal static class DependencyBaseline
{
    internal const int Revision=2;
    internal record Rule(string Id,string Target,string? File=null,bool Locked=false);
    internal static Rule[] Rules=>TargetFeed.Resolve();
    internal static readonly Rule[] Defaults=[
        new("Microsoft.PowerShell","7.7.1.0","pwsh.exe"),
        new("Python.Python.3.14","3.14.11","python.exe",true),
        new("Nvidia.CUDA","13.5","nvcc.exe",true),
        new("7zip.7zip","26.07","7z.exe"),
        new("BlenderFoundation.Blender","5.3.1","blender.exe"),
        new("BurntSushi.ripgrep.MSVC","16.0.0","rg.exe"),
        new("DenoLand.Deno","2.9.10","deno.exe"),
        new("Git.Git","2.56.1.2","git.exe"),new("GitHub.cli","2.108.0","gh.exe"),
        new("Gyan.FFmpeg.Shared","9.1","ffmpeg.exe"),
        new("ImageMagick.ImageMagick","7.1.2.38","magick.exe"),
        new("JohnMacFarlane.Pandoc","3.15","pandoc.exe"),
        new("Kitware.CMake","4.5.2","cmake.exe"),
        new("Meta.Zstandard","1.6.0","zstd.exe"),
        new("Microsoft.DotNet.SDK.10","10.0.405"),new("Microsoft.DotNet.SDK.11","11.0.101"),
        new("Microsoft.DotNet.SDK.9","9.0.321"),
        new("Microsoft.DotNet.DesktopRuntime.10","10.0.16"),
        new("Microsoft.DotNet.DesktopRuntime.11","11.0.1"),
        new("Microsoft.VisualStudio.BuildTools","18.13.2",null,true),
        new("Microsoft.VisualStudio.Community","18.13.2",null,true),
        new("MikeFarah.yq","4.55.1","yq.exe"),new("Ninja-build.Ninja","1.13.2","ninja.exe"),
        new("OliverBetz.ExifTool","13.71","exiftool.exe"),
        new("OpenJS.NodeJS.LTS","26.15.1","node.exe"),
        new("Rustlang.Rustup","1.29.4","rustup.exe",true),
        new("Starship.Starship","1.28.1","starship.exe"),
        new("ajeetdsouza.zoxide","0.11.0","zoxide.exe"),
        new("aria2.aria2","1.37.0","aria2c.exe"),new("astral-sh.uv","0.14.0","uv.exe"),
        new("jqlang.jq","1.8.2","jq.exe"),new("junegunn.fzf","0.77.0","fzf.exe"),
        new("pnpm.pnpm","12.31.0","pnpm.exe"),new("sharkdp.bat","0.27.0","bat.exe"),
        new("sharkdp.fd","10.5.2","fd.exe"),new("yt-dlp.yt-dlp","2026.12.12","yt-dlp.exe"),
        new("Obsidian.Obsidian","1.16.2","obsidian.cmd"),new("chrox.Readest","0.12.26","readest.cmd")
    ];
    internal record Row(Rule Spec,string Installed,string State,bool InPath,string Active,string? Candidate);
    internal static string CleanVersion(string? value)=>Regex.Match(value??"", @"^\d+(?:\.\d+){1,3}(?=\s|$)").Value;
    internal static string State(Rule r,string? version,BuildInventory.Item? tool){
        if(string.IsNullOrEmpty(version))return tool?.Matches>0?"Local":"Missing";
        if(!Version.TryParse(version,out var installed))return "Review";
        var target=new Version(r.Target);
        if(installed<target)return r.Locked?"Pinned":"Update";
        if(installed>target)return "Newer";
        if(r.File==null)return "Package";
        if(tool==null||tool.Matches==0)return "Check file";
        if(!tool.InPath)return "PATH";
        if(r.File=="pnpm.exe"&&Path.GetExtension(tool.Path).ToLowerInvariant() is ".cmd" or ".ps1"){
            var dir=Path.GetDirectoryName(tool.Path)!;
            if(Safe.Eq.Equals(dir,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"nodejs"))&&
                !File.Exists(Path.Combine(dir,@"node_modules\corepack\dist\pnpm.js"))){
                try{if(new FileInfo(tool.Path).Length<8192&&File.ReadAllText(tool.Path).Contains("corepack",StringComparison.OrdinalIgnoreCase))
                    return "Corepack";}
                catch(Exception e)when(e is IOException or UnauthorizedAccessException){return "Verify";}
            }
        }
        if(r.File=="pwsh.exe"||r.File=="python.exe"){
            if(!Version.TryParse(CleanVersion(tool.Version),out var active))return "Verify";
            if((active.Major,active.Minor,active.Build)!=(target.Major,target.Minor,target.Build))return "Shadowed";
        }
        if(r.File=="7z.exe"&&CleanVersion(tool.Version)!=r.Target)return "Verify";
        return r.File is "pwsh.exe" or "python.exe" or "7z.exe"?"Match":"Package";
    }
    static string Winget=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        @"Microsoft\WindowsApps\winget.exe");
    internal static (int Code,string Output) Run(string[] arguments,int seconds){
        var info=new ProcessStartInfo(Winget){UseShellExecute=false,CreateNoWindow=true,
            WorkingDirectory=Environment.SystemDirectory,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var arg in arguments)info.ArgumentList.Add(arg);
        info.Environment["PATH"]=BuildInventory.Current();
        using var proc=Process.Start(info)??throw new IOException("WinGet unavailable");
        var stdout=proc.StandardOutput.ReadToEndAsync();
        var stderr=proc.StandardError.ReadToEndAsync();
        if(!proc.WaitForExit(seconds*1000)){
            if(arguments[0] is "list" or "export")proc.Kill();
            throw new TimeoutException("WinGet timeout. Check for an active installer before retrying.");
        }
        return (proc.ExitCode,stdout.Result+"\n"+stderr.Result);
    }
    static Dictionary<string,string> Versions(){
        var folder=Directory.CreateTempSubdirectory("ss-");
        string path=Path.Combine(folder.FullName,"packages.json");
        var map=new Dictionary<string,string>(Safe.Eq);
        try{
            var result=Run(["export","--source","winget","--include-versions","--disable-interactivity","-o",path],150);
            Safe.Check(result.Code==0&&File.Exists(path),"WinGet export "+result.Code);
            using var json=JsonDocument.Parse(File.ReadAllBytes(path));
            foreach(var source in json.RootElement.GetProperty("Sources").EnumerateArray())
                foreach(var package in source.GetProperty("Packages").EnumerateArray()){
                    string id=package.GetProperty("PackageIdentifier").GetString()!;
                    string version=package.TryGetProperty("Version",out var ver)?ver.GetString()??"?":"?";
                    if(!map.TryAdd(id,version)&&map[id]!=version)map[id]="?";
                }
            Safe.Check(map.Count>0,"Empty WinGet inventory");
            return map;
        }finally{File.Delete(path);folder.Delete();}
    }
    internal static Row[] Read(bool candidates=false){
        if(candidates)TargetFeed.Refresh();
        var map=Versions();
        var tools=BuildInventory.Live("").ToDictionary(t=>t.Command,Safe.Eq);
        string listing="";
        if(candidates){
            var result=Run(["list","--upgrade-available","--source","winget","--disable-interactivity"],120);
            Safe.Check(result.Code==0||result.Code==unchecked((int)0x8A150014),"WinGet list "+result.Code);
            listing=result.Output;
        }
        return Rules.Select(r=>{
            string v=map.GetValueOrDefault(r.Id,"");
            var t=tools.GetValueOrDefault(r.File??"");
            var match=Regex.Match(listing,@"(?im)[ \t]"+Regex.Escape(r.Id)+@"[ \t]+"+Regex.Escape(v)+@"[ \t]+([0-9][0-9.\-a-z+]{0,40})(?=\s|$)");
            return new Row(r,v,State(r,v,t),t?.InPath==true,CleanVersion(t?.Version),match.Success?match.Groups[1].Value:null);
        }).ToArray();
    }
    internal static string[] Arguments(Row row){
        var rule=Rules.Single(r=>r==row.Spec);
        Safe.Check(!rule.Locked && (row.State=="Update"&&State(rule,row.Installed,null)=="Update"||
            row.State=="Missing"&&row.Installed==""),"Not eligible");
        return [row.State=="Update"?"upgrade":"install","--id",rule.Id,"--exact","--version",rule.Target,
            "--source","winget","--silent","--disable-interactivity","--accept-source-agreements","--accept-package-agreements"];
    }
    internal static string Apply(IEnumerable<Row> selection,Action<string> progress){
        var requested=selection.ToArray();
        var live=Read().ToDictionary(r=>r.Spec.Id);
        var log=new List<string>();
        foreach(var item in requested){
            var id=item.Spec.Id;
            progress(id);
            if(!live.Remove(id,out var r)||r.Installed!=item.Installed||r.Spec!=item.Spec||r.State!=item.State){
                log.Add(id+" · changed, skipped");continue;
            }
            var result=Run(Arguments(r),1200);
            log.Add(id+" · WinGet "+result.Code);
            if(result.Code is 3010 or 1641)break;
        }
        return string.Join("\n",log);
    }
}
