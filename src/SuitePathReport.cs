using System.Text;

namespace SharedSetup;

// Per-user output only. Resolve fixed package names, never read settings or run a tool.
internal static class SuitePathReport
{
    const string Title="AI Suite · Manuelle Pfade (SharedSetup)";
    const string FileName="Manuelle-Pfade.txt";

    internal static string Render(Install installed){
        var app=installed.Bundle.App;
        Safe.Check(SuiteInstall.Dedicated(app)&&app.Entry=="AI-Suite.exe");
        string root=Safe.Root(installed.Root);
        SuiteInstall.Separate(root);
        var report=new StringBuilder().AppendLine(Title)
            .AppendLine($"Version {app.Version} · Build {app.BuildRevision}").AppendLine()
            .AppendLine("Übernimm bei Bedarf den vollständigen Dateipfad in die jeweilige Anwendung.")
            .AppendLine("Trage Argumente separat ein. Externe Anwendungen wurden nicht umgestellt.").AppendLine();
        void Add(string label,string key,bool required=false){
            string path=Safe.Child(root,key);
            if(installed.Bundle.Files.ContainsKey(key)&&File.Exists(path))
                report.AppendLine(label).AppendLine(path).AppendLine();
            else Safe.Check(!required,"Missing installed file: "+key);
        }
        Add("Desktop-App",app.Entry,true);
        Add("Kommandozeile (CLI)","AI-Suite-CLI.exe",true);
        Add("MCP-Server über stdio · Programm","AI-Suite-CLI.exe",true);
        report.AppendLine("MCP-Argument").AppendLine("--mcp").AppendLine();
        Add("Privates Python der AI Suite",".suite-runtime-31411/Scripts/python.exe",true);
        Add("MCP-Skript","qwen4-stack/suite-mcp.py",true);
        Add("Python-Startskript","Start-AI-Suite.py");
        Add("PowerShell-Startskript","Start-AI-Suite.ps1");
        Add("PowerShell-Skript zum Beenden","Stop-AI-Suite.ps1");
        Add("Weboberfläche","AI-Suite-WebUI.py");
        Add("Lokale API","qwen4-stack/suite-api.py");
        Add("Orchestrator","qwen4-stack/orchestrator.py");
        Add("Modell-Router","model-router/start_router.py");
        Add("Tagesbericht","qwen4-stack/daily-report.py");
        Add("LoRA-Klassifizierung","qwen4-stack/classify-loras.py");
        Add("Programmeinstellungen","qwen4-stack/suite-settings.json");
        report.AppendLine("Modelle und externe Programme")
            .AppendLine("Ihre Speicherorte bleiben unverändert. Die folgenden Dateien enthalten nur Voreinstellungen.").AppendLine();
        Add("Modellpaare","config/pair-models.ini");
        foreach(var file in new[]{"models.ini","models-omp.ini","models-lu.ini"})
            Add("Modellprofil","models/llm/qwen4-35b-a3b/"+file);
        return report.ToString();
    }

    // A hard link is not a reparse point. Reject it before replacing any previous report.
    [System.Runtime.InteropServices.DllImport("kernel32.dll",ExactSpelling=true)]
    static extern bool GetFileInformationByHandleEx(Microsoft.Win32.SafeHandles.SafeFileHandle file,
        int infoClass,out StandardInfo info,int size);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit,Size=24)]
    struct StandardInfo { [System.Runtime.InteropServices.FieldOffset(16)] public uint Links; }

    internal static void Save(string home,string text){
        home=Safe.Root(home);
        string path=Safe.Child(home,FileName);
        if(File.Exists(path))Safe.Check(new FileInfo(path).Length<=1024*1024,"Existing user file");
        string? before=Safe.Current(path);
        if(before!=null){
            using var reader=File.OpenText(path);
            Safe.Check(reader.BaseStream is FileStream existing &&
                GetFileInformationByHandleEx(existing.SafeFileHandle,1,out var info,24) && info.Links==1 &&
                reader.ReadLine()==Title,"Existing user file or link");
        }
        string temp=Safe.Child(home,Guid.NewGuid().ToString("N")+".tmp");
        bool created=false;
        try{
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                stream.Write(Encoding.UTF8.GetBytes(text));
                stream.Flush(true);
            }
            Safe.Root(home);
            Safe.Check(Safe.Current(path)==before,"Report changed");
            File.Move(temp,path,before!=null);
        }finally{if(created&&File.Exists(temp))File.Delete(temp);}
    }

    internal static bool TryWrite(Install installed){
        try{
            string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SharedSetup","v1","suite");
            SuiteInstall.Separate(home);
            Safe.Check(!Safe.Eq.Equals(home,installed.Root) &&
                !home.StartsWith(installed.Root+"\\",StringComparison.OrdinalIgnoreCase));
            Save(home,Render(installed));
            return true;
        }catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException or System.Security.SecurityException){return false;}
    }
}
