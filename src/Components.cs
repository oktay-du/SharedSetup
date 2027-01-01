using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SharedSetup;

record Dependency(string Id,string Purpose,string Provider,string Version,string Channel,
    string File,string Digest,string License,bool Required=false,string? Url=null,long Bytes=0)
{
    public void Validate(){
        Safe.Check(Regex.IsMatch(Id,@"\A[a-z][a-z0-9-]{0,62}\z") &&
            Regex.IsMatch(Digest,@"\A[a-fA-F0-9]{64}\z") && !string.IsNullOrWhiteSpace(Version+Purpose+Provider));
        Safe.Leaf(File);
        Safe.Relative(License);
        if(Url!=null){
            var u=new Uri(Url);
            Safe.Check(u.Scheme=="https" && u.UserInfo=="" && !u.IsLoopback && Bytes>0 &&
                Channel is "nightly" or "preview" or "alpha" or "beta" or "rc" or "dev" or "testing");
        }
    }
}

static class Components
{
    static string Base=>Safe.Root(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"App-Verbund"));
    static string Inventory=>Safe.Child(Base,"SharedSetup/inventory.json");
    static string Target(Dependency d)=>Safe.Child(Base,"Runtimes/"+d.Id+"/"+d.Digest+"/"+d.File);
    static string Token(Dependency d)=>d.Id+"/"+d.Digest.ToUpperInvariant();
    static Dictionary<string,string> Load(){
        if(!File.Exists(Inventory))return new();
        using var json=JsonDocument.Parse(File.ReadAllBytes(Inventory));
        if(!json.RootElement.TryGetProperty("sharedSetupV1Paths",out var table))return new();
        return table.Deserialize<Dictionary<string,string>>()!;
    }
    public static string Locate(Dependency d){
        var registered=Load().GetValueOrDefault(Token(d),Target(d));
        if(File.Exists(registered))return registered;
        foreach(var file in BuildInventory.Candidates(d.File)){
            try{if(Matches(d,file))return file;}
            catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException){}
        }
        return registered;
    }
    public static bool Matches(Dependency d,string path)
    {
        Safe.Root(Path.GetDirectoryName(path)!);
        Safe.Leaf(Path.GetFileName(path));
        return Safe.Eq.Equals(Path.GetFileName(path),d.File) && Safe.Eq.Equals(Safe.Current(path),d.Digest);
    }
    public static void Register(Dependency d,string path)
    {
        using var gate=new Mutex(false,@"Local\SharedSetup-Inventory-v1");
        try {Safe.Check(gate.WaitOne(0),"Busy");}catch(AbandonedMutexException){}
        try{
            Safe.Check(Matches(d,path),d.Id);
            Directory.CreateDirectory(Path.GetDirectoryName(Inventory)!);
            var doc=File.Exists(Inventory)?JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(File.ReadAllBytes(Inventory))!:new();
            var table=Load();
            table[Token(d)]=path;
            doc["sharedSetupV1Paths"]=JsonSerializer.SerializeToElement(table);
            Safe.Save(Inventory,doc);
        }finally{gate.ReleaseMutex();}
    }
    public static async Task Download(Dependency d,CancellationToken token)
    {
        d.Validate();
        Safe.Check(d.Url!=null);
        var target=Target(d);
        if(!File.Exists(target)){
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            string tmp=target+".part-"+Guid.NewGuid().ToString("N");
            try{
                using var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromMinutes(30)};
                using var res=await client.GetAsync(d.Url,HttpCompletionOption.ResponseHeadersRead,token);
                res.EnsureSuccessStatusCode();
                using(var input=await res.Content.ReadAsStreamAsync(token))
                using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write)){
                    var data=new byte[131072];
                    int n;
                    while((n=await input.ReadAsync(data,token))>0){
                        Safe.Check(output.Position+n<=d.Bytes);
                        await output.WriteAsync(data.AsMemory(0,n),token);
                    }
                    Safe.Check(output.Length==d.Bytes);
                }
                Safe.Check(Safe.Eq.Equals(Safe.Hash(tmp),d.Digest));
                token.ThrowIfCancellationRequested();
                File.Move(tmp,target);
            }finally{if(File.Exists(tmp)) File.Delete(tmp);}
        }
        Register(d,target);
    }
}
