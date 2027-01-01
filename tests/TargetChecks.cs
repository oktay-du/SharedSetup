using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;

namespace SharedSetup;
internal static class TargetChecks {
    sealed class Feed(byte[] json,HttpStatusCode code):HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
            if(req.RequestUri!.AbsoluteUri!=TargetFeed.Source||req.Method!=HttpMethod.Get||req.Headers.Authorization!=null||req.Content!=null)
                throw new Exception("Unexpected feed request");
            return Task.FromResult(new HttpResponseMessage(code){Content=new ByteArrayContent(json)});
        }
    }
    internal static void Test(Action<bool> check,Action<Action> reject){
        var current=TargetFeed.Embedded();
        string future=(Version.Parse(current.Versions["7zip.7zip"]).Major+1)+".10";
        var versions=new Dictionary<string,string>(current.Versions){["7zip.7zip"]=future};
        byte[] Snapshot(int delta=1)=>JsonSerializer.SerializeToUtf8Bytes(new TargetFeed.Snapshot(current.Revision+delta,versions));
        TargetFeed.Snapshot Receive(byte[] data,HttpStatusCode code=HttpStatusCode.OK){
            using var client=new HttpClient(new Feed(data,code));
            return TargetFeed.Download(client,current,CancellationToken.None).GetAwaiter().GetResult();
        }
        check(Receive(Snapshot()).Versions["7zip.7zip"]==future);
        check(current.Versions["7zip.7zip"]!=future);
        string cache=Path.Combine(Path.GetTempPath(),"test-targets-"+Guid.NewGuid().ToString("N"),"windows.json");
        try{
            check(TargetFeed.LoadVerified(cache).Revision==current.Revision);
            check(TargetFeed.Accept(cache,Receive(Snapshot())).Revision==current.Revision+1);
            check(TargetFeed.LoadVerified(cache).Versions["7zip.7zip"]==future);
            reject(()=>TargetFeed.Accept(cache,current));
            reject(()=>TargetFeed.Accept(cache,current with {Revision=current.Revision+1}));
            check(TargetFeed.LoadVerified(cache).Versions["7zip.7zip"]==future);
            File.WriteAllText(cache,"{bad");
            check(TargetFeed.LoadVerified(cache).Revision==current.Revision);
        }finally{
            File.Delete(cache);
            if(Directory.Exists(Path.GetDirectoryName(cache)))Directory.Delete(Path.GetDirectoryName(cache)!);
        }
        reject(()=>Receive(Snapshot(0)));
        reject(()=>Receive(Snapshot(-1)));
        reject(()=>Receive(Snapshot(),HttpStatusCode.Redirect));
        reject(()=>Receive(Snapshot(),HttpStatusCode.NotFound));
        reject(()=>Receive(new byte[32769]));
        versions["7zip.7zip"]="1.10";reject(()=>Receive(Snapshot()));
        versions["7zip.7zip"]="27.10 --source other";reject(()=>Receive(Snapshot()));
        versions["7zip.7zip"]=future;versions["Python.Python.3.14"]="3.15.0";reject(()=>Receive(Snapshot()));
        versions["Python.Python.3.14"]=current.Versions["Python.Python.3.14"];
        versions["Microsoft.PowerShell"]="99.1";reject(()=>Receive(Snapshot()));
        versions["Microsoft.PowerShell"]=current.Versions["Microsoft.PowerShell"];
        check(!BatchTools.LlamaComplete(AppContext.BaseDirectory));
        versions["New.Package"]="1.0";reject(()=>Receive(Snapshot()));
        versions.Remove("7zip.7zip");reject(()=>Receive(Snapshot()));
        check(BatchTools.Catalog.Length==11);
        check(BatchTools.Catalog.All(t=>BuildInventory.Catalog.Any(c=>c.File==t.Command)));
        check(BatchTools.Catalog.Select(t=>ToolDigests.Get(t.Key)).Distinct().Count()==11);
        check(BatchTools.Catalog.All(t=>Convert.FromHexString(ToolDigests.Get(t.Key)).Length==32));
        string root=Directory.CreateTempSubdirectory("ss-batch-test-").FullName;
        try{
            void Extract(params string[] names){
                using var buf=new MemoryStream();
                using(var zip=new ZipArchive(buf,ZipArchiveMode.Create,true))
                    foreach(var name in names){using var entry=zip.CreateEntry(name).Open();entry.WriteByte(42);}
                buf.Position=0;BatchTools.Unpack(buf,root);
            }
            reject(()=>Extract("../other.txt"));
            reject(()=>Extract("C:/invalid"));
            reject(()=>Extract("NUL.exe"));
            reject(()=>Extract("file.exe:alt"));
            reject(()=>Extract("a.txt","A.txt"));
            check(File.ReadAllBytes(Path.Combine(root,"a.txt")).Single()==42);
        }finally{
            File.Delete(Path.Combine(root,"a.txt"));
            Directory.Delete(root);
        }
    }
}
