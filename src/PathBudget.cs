namespace SharedSetup;

internal static class PathBudget
{
    internal const int Limit=8191;
    internal const int Headroom=2600; // Advisory space for a VS developer shell, not a Windows limit.
    internal const int LegacyFileLimit=260;
    internal static string Machine=>Environment.GetEnvironmentVariable("Path",EnvironmentVariableTarget.Machine)??"";
    internal static string User=>Environment.GetEnvironmentVariable("Path",EnvironmentVariableTarget.User)??"";
    internal static string Join(string? a,string? b)=>string.IsNullOrEmpty(a)?b??"":string.IsNullOrEmpty(b)?a:a+";"+b;
    internal static string Canonical(string entry){
        string v=Environment.ExpandEnvironmentVariables(entry.Trim().Trim('"'));
        return Path.TrimEndingDirectorySeparator(v);
    }
    internal static bool Contains(string? value,string bin)=>(value??"").Split(';',StringSplitOptions.RemoveEmptyEntries)
        .Any(s=>StringComparer.OrdinalIgnoreCase.Equals(Canonical(s),Canonical(bin)));
    internal static bool Present(string machine,string? user,string bin)=>Contains(machine,bin)||Contains(user,bin);
    internal static int Count(string machine,string? user)=>Environment.ExpandEnvironmentVariables(Join(machine,user)).Length;
    internal static bool Fits(int length)=>length<=(Limit-"set \"PATH=\"".Length);
    internal static bool Warn(int length)=>length>Limit-Headroom;
    internal static string Short(Profile profile){
        string id=profile.Id;
        if(id.Length>16)id=id[..7]+"-"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id)))[..8];
        string suggestion=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Apps","ss-"+id);
        return profile.Default.Length<=suggestion.Length ? profile.Default : suggestion;
    }
    internal static int Longest(string root,IEnumerable<string> rel)=>Path.TrimEndingDirectorySeparator(root).Length+1+rel.Select(x=>x.Length).DefaultIfEmpty(0).Max();
    internal static void SelfTest(){
        if(!Present(@"C:\Tools\",null,@"c:\tools") || !Contains("\"C:\\Other\";C:\\Bin",@"C:\other") ||
           Present(@"C:\toolset","",@"C:\tools") || !Contains(@"%SystemRoot%\System32",Environment.SystemDirectory) ||
           Count("a","b")!=3 || Count("a",null)!=1 || Count("%SystemRoot%","")!=Environment.GetEnvironmentVariable("SystemRoot")!.Length ||
           !Warn(6455) || Warn(4426) || Fits(8191) || !Fits(8180) || Longest(@"C:\app",["bin/x.exe"])!=16)
            throw new InvalidOperationException("PATH budget test");
    }
}
