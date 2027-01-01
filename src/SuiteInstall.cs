namespace SharedSetup;

// Both historical roots can contain a live profile and unrelated programs.
// The old receipt is a rollback record only, never a source of package files.
internal static class SuiteInstall
{
    internal const string SharedRoot=@"C:\AI";
    internal static string TestRoot=>Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),@"Programs\SharedSetup-v3-Tests\suite");

    internal static bool Dedicated(Profile app)=>app.Id=="suite" && app.Folder=="AI-Suite";
    static bool Historical(string root)=>Safe.Eq.Equals(root,SharedRoot)||Safe.Eq.Equals(root,TestRoot);
    internal static bool Switching(Profile app,Install? current)=>
        Dedicated(app) && current!=null && Historical(current.Root);

    internal static void Separate(string path){
        string full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        foreach(var old in new[]{SharedRoot,TestRoot})
            Safe.Check(!Safe.Eq.Equals(full,old) && !full.StartsWith(old+"\\",StringComparison.OrdinalIgnoreCase)
                && !old.StartsWith(full+"\\",StringComparison.OrdinalIgnoreCase),"Protected AI Suite location: "+old);
    }

    internal static bool Available(string target){
        try{
            Separate(target);
            var root=Safe.Root(target);
            return !Directory.Exists(root)||!Directory.EnumerateFileSystemEntries(root).Any();
        }catch(Exception e) when(e is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException){
            return false;
        }
    }

    internal static bool Check(Profile app,Install? current,Options request){
        if(!Dedicated(app))return false;
        Separate(request.Target);
        bool importShared=request.Legacy!=null && Safe.Eq.Equals(request.Legacy,SharedRoot);
        if(request.Legacy!=null&&!importShared)Separate(request.Legacy);
        if(!Switching(app,current)){
            if(current!=null)Separate(current.Root);
            return false;
        }
        var prior=current!.Bundle.App;
        Safe.Check(request.Action=="install" && (request.Legacy==null||importShared) &&
            Safe.Eq.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.Target)),app.Default),
            "Choose Install in the dedicated AI-Suite folder. The old location is protected.");
        Safe.Check(prior.Id==app.Id && prior.Name==app.Name && app.Name=="AI Suite" &&
            prior.Entry==app.Entry && app.Entry=="AI-Suite.exe" && current.Bundle.Files.ContainsKey(prior.Entry),
            "Unexpected AI Suite registration");
        Safe.Check(Engine.Upgrade(prior,app,false,false,false),"AI Suite needs a newer version or build");
        return true;
    }

    internal static void CheckRollback(Profile app,Journal journal){
        if(!Dedicated(app))return;
        if(Switching(app,journal.Before)){
            Safe.Check(journal.SuiteSwitch && journal.After!=null && Dedicated(journal.After.Bundle.App) &&
                Safe.Eq.Equals(journal.After.Root,app.Default),"Use the original installer for legacy recovery");
            Check(journal.After!.Bundle.App,journal.Before,new Options("install",journal.After.Root));
        }else if(journal.Before!=null)Separate(journal.Before.Root);
        if(journal.After!=null)Separate(journal.After.Root);
        foreach(var edit in journal.Edits)Separate(edit.File);
    }
}
