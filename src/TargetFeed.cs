using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SharedSetup;

// Only version data from the canonical SharedSetup repository. No filenames,
// package providers, commands or hashes can be replaced through this feed.
internal static class TargetFeed
{
    internal const string Source="https://raw.githubusercontent.com/oktay-du/SharedSetup/main/catalog/windows.json";
    const int MaxBytes=32768;
    internal sealed record Snapshot(int Revision,Dictionary<string,string> Versions);
    static string FileName=>Safe.Child(Safe.Root(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SharedSetup")),"catalog/windows.json");
    static readonly JsonSerializerOptions Strict=new(){
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties=false,MaxDepth=4
    };
    internal static Snapshot Embedded()=>new(DependencyBaseline.Revision,
        DependencyBaseline.Defaults.ToDictionary(x=>x.Id,x=>x.Target,StringComparer.Ordinal));
    internal static Snapshot Parse(byte[] bytes,Snapshot prior){
        Safe.Check(bytes.Length is >0 and <=MaxBytes,"Catalog size");
        var next=JsonSerializer.Deserialize<Snapshot>(bytes,Strict)??throw new InvalidDataException("Catalog JSON");
        Safe.Check(next.Versions!=null&&next.Versions.Count==prior.Versions.Count&&next.Revision>=prior.Revision,"Invalid catalog revision or count");
        foreach(var rule in DependencyBaseline.Defaults){
            var before=prior.Versions[rule.Id];
            if(!next.Versions!.TryGetValue(rule.Id,out string? target)||target==null||
                !Regex.IsMatch(target,@"\A[0-9]{1,9}(\.[0-9]{1,9}){1,3}\z")||!Version.TryParse(target,out var version))
                throw new InvalidDataException("Invalid target "+rule.Id);
            if(rule.Id=="Microsoft.PowerShell")Safe.Check(version.Build>=0,"PowerShell version");
            var old=Version.Parse(before);
            Safe.Check(version>=old&&(version>old||target==before),"Target downgrade "+rule.Id);
            if(rule.Locked||next.Revision==prior.Revision)Safe.Check(before==target,"Pinned or conflicting target "+rule.Id);
            if(rule.Id.StartsWith("Microsoft.DotNet.",StringComparison.Ordinal))
                Safe.Check(version.Major==old.Major,"SDK channel");
        }
        return next;
    }
    internal static Snapshot LoadVerified(string file){
        var built=Embedded();
        try{
            Safe.Plain(file);
            if(File.Exists(file)&&new FileInfo(file).Length<=MaxBytes)return Parse(File.ReadAllBytes(file),built);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException){}
        return built;
    }
    static Snapshot Cached(){
        if(PathMaintenance.Admin)return Embedded();
        try{return LoadVerified(FileName);}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException){return Embedded();}
    }
    internal static Snapshot Accept(string file,Snapshot next){
        var latest=LoadVerified(file);
        next=Parse(JsonSerializer.SerializeToUtf8Bytes(next),latest);
        if(next.Revision==latest.Revision)return latest;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        Safe.Save(file,next);
        var saved=LoadVerified(file);
        Safe.Check(saved.Revision==next.Revision,"Catalog write");
        return Parse(JsonSerializer.SerializeToUtf8Bytes(saved),next);
    }
    static volatile Snapshot? active;
    internal static Snapshot Current=>active??=Cached();
    internal static string Status{get;private set;}="Local";
    internal static async Task<Snapshot> Download(HttpClient client,Snapshot prior,CancellationToken cancel){
        using var request=new HttpRequestMessage(HttpMethod.Get,Source);
        request.Headers.UserAgent.ParseAdd("SharedSetup/4.5");
        using var res=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel).ConfigureAwait(false);
        Safe.Check(res.StatusCode==HttpStatusCode.OK,"GitHub "+(int)res.StatusCode);
        Safe.Check(res.Content.Headers.ContentLength is null or <=MaxBytes,"Catalog size");
        using var stream=await res.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
        var bytes=new byte[MaxBytes+1];
        int length=0;
        while(length<bytes.Length){
            int n=await stream.ReadAsync(bytes.AsMemory(length),cancel).ConfigureAwait(false);
            if(n==0)break;
            length+=n;
        }
        return Parse(bytes[..length],prior);
    }
    internal static void Refresh(){
        try{
            Safe.Check(!PathMaintenance.Admin,"Run as user");
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
            var next=Download(client,Current,timeout.Token).GetAwaiter().GetResult();
            using var gate=new Mutex(false,@"Local\SharedSetup-WindowsTargets");
            try{Safe.Check(gate.WaitOne(2500),"Busy");}catch(AbandonedMutexException){}
            try{
                active=Accept(FileName,next);Status="GitHub";
            }finally{gate.ReleaseMutex();}
        }catch(Exception e)when(e is IOException or InvalidDataException or HttpRequestException or
            OperationCanceledException or UnauthorizedAccessException or JsonException or ArgumentException){
            Status="Offline · "+(e is InvalidDataException?e.Message:e.GetType().Name);
        }
    }
    internal static DependencyBaseline.Rule[] Resolve()=>DependencyBaseline.Defaults
        .Select(r=>r with{Target=Current.Versions[r.Id]}).ToArray();
}
