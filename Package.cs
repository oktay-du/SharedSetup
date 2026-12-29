using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SharedSetup;

record Profile(string Id,string Name,string Version,string Folder,string Entry,
               string[] Licenses,string[] Preserve,bool AllowMove=false,Dependency[]? Components=null,int BuildRevision=0)
{
    [System.Text.Json.Serialization.JsonIgnore] public string Default => Folder==@"C:\AI"?Folder:Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs",Folder);
    public void Validate()
    {
        Safe.Check(Regex.IsMatch(Id,@"\A[a-z][a-z0-9-]{0,62}\z") && Name.Length<=75);
        Safe.Leaf(Name);
        Safe.Check(BuildRevision>=0);
        Safe.Check(Regex.IsMatch(Version,@"\A\d+\.\d+\.\d+\z") && System.Version.TryParse(Version,out _));
        if(Folder!=@"C:\AI") Safe.Leaf(Folder);
        Safe.Relative(Entry);
        Safe.Check(Entry.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) && Licenses.Length>0);
        foreach(var path in Licenses.Concat(Preserve)) Safe.Relative(path);
        Safe.Check(!Licenses.Any(p=>p.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)));
        Safe.Check(!Preserve.Any(p=>Safe.Eq.Equals(p,Entry)||Entry.StartsWith(p+"/",StringComparison.OrdinalIgnoreCase)));
        foreach(var dependency in Components??[]){
            dependency.Validate();
            Safe.Check(Licenses.Contains(dependency.License,Safe.Eq));
        }
    }
}

static class Safe
{
    public static readonly StringComparer Eq=StringComparer.OrdinalIgnoreCase;
    public static void Check(bool ok,string why="Invalid package or path")
    {
        if(!ok) throw new InvalidDataException(why);
    }
    public static void Leaf(string name)
    {
        Check(name.Length is >0 and <=255 && name.Trim()==name && !name.EndsWith('.') &&
            name.IndexOfAny(Path.GetInvalidFileNameChars())<0 &&
            !Regex.IsMatch(name,@"^(con|prn|aux|nul|conin\$|conout\$|com[0-9¹²³]|lpt[0-9¹²³])(\s*\.|$)",RegexOptions.IgnoreCase),name);
    }
    public static void Relative(string path)
    {
        Check(!path.Contains('\\'));
        foreach(var part in path.Split('/')) Leaf(part);
    }
    public static void Plain(string path)
    {
        try { Check((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"Link: "+path); }
        catch(FileNotFoundException) {}
        catch(DirectoryNotFoundException) {}
    }
    public static string Root(string path)
    {
        Check(Regex.IsMatch(path,@"^[a-zA-Z]:[\\/]") && !path[3..].Contains(':'));
        var root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        Check(root.Length>3 && !File.Exists(root) && new DriveInfo(root[..3]).DriveType==DriveType.Fixed);
        foreach(var item in root[3..].Split('\\')) Leaf(item);
        for(var dir=new DirectoryInfo(root);dir!=null;dir=dir.Parent) Plain(dir.FullName);
        return root;
    }
    public static string Child(string root,string path)
    {
        Relative(path);
        string full=root;
        foreach(var part in path.Split('/')) {
            full=Path.Combine(full,part);
            Plain(full);
        }
        return full;
    }
    public static string Hash(Stream stream)=>Convert.ToHexString(SHA256.HashData(stream));
    public static string Hash(string file)
    {
        using var stream=File.OpenRead(file);
        return Hash(stream);
    }
    public static string? Current(string file)
    {
        Plain(file);
        if(Directory.Exists(file)) throw new IOException(file);
        return File.Exists(file)?Hash(file):null;
    }
    public static void Save<T>(string file,T value)
    {
        string temp=file+"."+Guid.NewGuid().ToString("N");
        Plain(file);
        using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)) {
            JsonSerializer.Serialize(f,value);
            f.Flush(true);
        }
        File.Move(temp,file,true);
    }
}

record Bundle(Profile App,Dictionary<string,string> Files,string Engine,Baseline[]? Baselines=null);
class Package : IDisposable
{
    const string Tag="SharedSetup-v3!";
    public static bool Packed(){
        using var s=File.OpenRead(Self);
        s.Seek(-Tag.Length,SeekOrigin.End);
        var bytes=new byte[Tag.Length];
        s.ReadExactly(bytes);
        return Encoding.ASCII.GetString(bytes)==Tag;
    }
    public static string Self=>Environment.ProcessPath!;
    public static void Pack(string profile,string source,string output,string? inventory=null,string? pin=null)
    {
        var app=JsonSerializer.Deserialize<Profile>(File.ReadAllBytes(profile),new JsonSerializerOptions{
            UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow})!;
        app.Validate();
        var origins=Baseline.Load(inventory,pin,app);
        var root=Safe.Root(Path.GetFullPath(source));
        var target=Path.GetFullPath(output);
        Safe.Check(!target.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase) && !File.Exists(target) && !File.Exists(target+".lock.json") && !Path.GetFullPath(profile).StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase));
        var files=new Dictionary<string,string>(Safe.Eq);
        var tmp=target+Guid.NewGuid().ToString("N");
        try {
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.ReadWrite)) {
                using(var engine=File.OpenRead(Self)) engine.CopyTo(f);
                long offset=f.Position;
                using(var zip=new ZipArchive(f,ZipArchiveMode.Create,true)) {
                    void Add(string dir) {
                        foreach(var file in Directory.EnumerateFileSystemEntries(dir).Order(StringComparer.Ordinal)) {
                            string key=Path.GetRelativePath(root,file).Replace('\\','/');
                            Safe.Check(!Safe.Eq.Equals(key,".sharedsetup"),"Reserved file");
                            Safe.Child(root,key);
                            if(Directory.Exists(file)){Add(file);continue;}
                            using var input=File.OpenRead(file);
                            files.Add(key,Safe.Hash(input));
                            input.Position=0;
                            using var entry=zip.CreateEntry(key,CompressionLevel.Fastest).Open();
                            input.CopyTo(entry);
                        }
                    }
                    Add(root);
                    Safe.Check(files.ContainsKey(app.Entry) && app.Licenses.All(files.ContainsKey),"Launcher or license missing");
                    foreach(var license in app.Licenses){
                        string text=File.ReadAllText(Safe.Child(root,license));
                        Safe.Check(!string.IsNullOrWhiteSpace(text),"Missing license");
                    }
                    using var meta=zip.CreateEntry(".sharedsetup").Open();
                    JsonSerializer.Serialize(meta,new Bundle(app,files,Safe.Hash(Self),origins));
                }
                long end=f.Position;
                f.Position=offset;
                byte[] digest=SHA256.HashData(f);
                f.Position=end;
                f.Write(digest);
                f.Write(BitConverter.GetBytes(offset));
                f.Write(Encoding.ASCII.GetBytes(Tag));
            }
            File.Move(tmp,target);
            Safe.Save(target+".lock.json",new {setupVersion="v3",buildRevision=app.BuildRevision,baselineDigest=pin,setupDigest=Safe.Hash(Self),
                profileDigest=Safe.Hash(profile),installerDigest=Safe.Hash(target),
                payloadDigest=Safe.Hash(new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(files)))});
        } finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }
    public readonly Bundle Info;
    public Profile App=>Info.App;
    readonly ZipArchive zip;
    readonly FileStream file;
    public Package()
    {
        file=File.OpenRead(Self);
        long end=file.Length-Tag.Length-40;
        file.Position=end;
        using var reader=new BinaryReader(file,Encoding.ASCII,true);
        var hash=reader.ReadBytes(32);
        long offset=reader.ReadInt64();
        Safe.Check(Encoding.ASCII.GetString(reader.ReadBytes(Tag.Length))==Tag && offset>0 && offset<end,"Use --pack <profile.json> <payload> <output.exe>");
        file.Position=0;
        using var h=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buf=new byte[131072];
        while(file.Position<offset){
            int n=file.Read(buf,0,(int)Math.Min(buf.Length,offset-file.Position));
            if(n==0) throw new EndOfStreamException();
            h.AppendData(buf,0,n);
        }
        var engine=Convert.ToHexString(h.GetHashAndReset());
        while(file.Position<end){
            int n=file.Read(buf,0,(int)Math.Min(buf.Length,end-file.Position));
            if(n==0) throw new EndOfStreamException();
            h.AppendData(buf,0,n);
        }
        Safe.Check(h.GetHashAndReset().SequenceEqual(hash),"Package checksum mismatch");
        file.Position=0;
        zip=new ZipArchive(file,ZipArchiveMode.Read,true);
        using var meta=zip.GetEntry(".sharedsetup")!.Open();
        Info=JsonSerializer.Deserialize<Bundle>(meta)!;
        Safe.Check(Info.Engine==engine,"Engine checksum mismatch");
        App.Validate();
        foreach(var b in Info.Baselines??[])b.Validate(App);
        var keys=new HashSet<string>(Safe.Eq);
        foreach(var key in Info.Files.Keys){Safe.Relative(key);Safe.Check(keys.Add(key) && !Safe.Eq.Equals(key,".sharedsetup"));}
        Safe.Check(keys.Contains(App.Entry)&&zip.Entries.Count==keys.Count+1);
        var names=new HashSet<string>(zip.Entries.Select(e=>e.FullName),StringComparer.Ordinal);
        Safe.Check(names.Count==zip.Entries.Count && Info.Files.Keys.All(names.Contains) &&
            App.Licenses.All(names.Contains) && names.Contains(App.Entry),"Archive index mismatch");
    }
    public string License(string name){
        using var s=zip.GetEntry(name)!.Open();
        using var r=new StreamReader(s);
        var value=r.ReadToEnd();
        Safe.Check(!string.IsNullOrWhiteSpace(value));
        return value;
    }
    public void Extract(string key,string dest)
    {
        using var input=zip.GetEntry(key)!.Open();
        using var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write);
        input.CopyTo(output);
        output.Flush(true);
    }
    public void Dispose(){zip.Dispose();file.Dispose();}
}
