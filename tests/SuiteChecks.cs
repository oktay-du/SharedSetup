using System.Text.Json;

namespace SharedSetup;

static class SuiteChecks
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern bool CreateHardLink(string name,string existing,IntPtr attributes);

    public static void Test(Action<bool> check,Action<Action> reject){
        var app=new Profile("suite","AI Suite","1.5.5","AI-Suite","AI-Suite.exe",["LICENSE"],[],BuildRevision:4);
        var old=app with{Folder=SuiteInstall.SharedRoot,BuildRevision=2};
        var files=new Dictionary<string,string>{{app.Entry,new string('A',64)}};
        var prior=new Install(new Bundle(old,files,"prior"),SuiteInstall.SharedRoot,true,false,true,"prior.exe");
        var after=new Install(new Bundle(app,files,"new"),app.Default,true,false,false,"new.exe");
        var install=new Options("install",app.Default);
        var template=System.Text.Json.Nodes.JsonNode.Parse("""{"schema":1,"audit_include_content":false,"confirm_gpu_actions":true}""")!.AsObject();
        var local=System.Text.Json.Nodes.JsonNode.Parse("""{"schema":0,"routing":{"mode_switch_policy":"automatic","command":"test"},"qwen4":{"idle_seconds":30},"theme":"dark","font_scale":99,"audit_include_content":true,"confirm_gpu_actions":false,"token":"test"}""")!.AsObject();
        var upgraded=SuiteProfiles.Upgrade(local,template);
        check((string?)upgraded["mode_switch_policy"]=="automatic"&&(int?)upgraded["qwen4_idle_seconds"]==30);
        check(!upgraded.ContainsKey("command")&&!upgraded.ContainsKey("token")&&!upgraded.ContainsKey("font_scale"));
        check((bool?)upgraded["confirm_gpu_actions"]==true&&(bool?)upgraded["audit_include_content"]==false);
        check((string?)upgraded["theme"]=="dark");
        check(app.Default==Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Programs\AI-Suite"));
        check(SuiteInstall.Dedicated(app)&&!SuiteInstall.Dedicated(old));
        check(!SuiteInstall.Check(app,null,install));
        check(!SuiteInstall.Check(app,after,new Options("update",app.Default)));
        check(!SuiteInstall.Check(app with{Id="other"},prior,install));
        check(!SuiteInstall.Switching(app,prior with{Root=@"C:\AI2"}));
        foreach(string root in new[]{SuiteInstall.SharedRoot,SuiteInstall.TestRoot}){
            var state=prior with{Root=root};
            check(SuiteInstall.Check(app,state,install));
            check(SuiteInstall.Check(app,state,install with{Legacy=SuiteInstall.SharedRoot}));
            reject(()=>SuiteInstall.Check(app,state,install with{Target=app.Default+"-other"}));
            reject(()=>SuiteInstall.Check(app,state,install with{Legacy=app.Default+"-other"}));
            foreach(var action in new[]{"install","move","update","adopt","repair","integrate","uninstall"}){
                reject(()=>SuiteInstall.Check(app,state,new Options(action,root)));
                if(action!="install")reject(()=>SuiteInstall.Check(app,state,new Options(action,app.Default)));
            }
            reject(()=>SuiteInstall.Check(app,null,install with{Target=Path.Combine(root,"subdir")}));
            reject(()=>SuiteInstall.Check(app with{BuildRevision=2},state,install));
            reject(()=>SuiteInstall.Check(app with{BuildRevision=1},state,install));
            reject(()=>SuiteInstall.Check(app with{Version="1.5.4"},state,install));
            reject(()=>SuiteInstall.Check(app with{Name="Another"},state,install));
            reject(()=>SuiteInstall.Check(app,state with{Bundle=state.Bundle with{App=old with{Id="other"}}},install));
            var journal=new Journal(state,after,[new(Path.Combine(app.Default,app.Entry),null,"new",0)],
                @"C:\AI;C:\AI",@"C:\AI;C:\AI",SuiteSwitch:true);
            var roundtrip=JsonSerializer.Deserialize<Journal>(JsonSerializer.Serialize(journal))!;
            SuiteInstall.CheckRollback(app,roundtrip);
            check(roundtrip.Before!.Root==root&&roundtrip.After!.Root==app.Default&&roundtrip.OldPath==roundtrip.NewPath);
            reject(()=>SuiteInstall.CheckRollback(app,journal with{SuiteSwitch=false}));
            reject(()=>SuiteInstall.CheckRollback(app,journal with{Edits=[new(Path.Combine(root,app.Entry),"old",null,0)]}));
            reject(()=>SuiteInstall.CheckRollback(app,new Journal(null,state,[],null,null)));
        }
        var sample=Directory.CreateTempSubdirectory("suite-report-");
        try{
            var root=sample.CreateSubdirectory("app");
            var home=sample.CreateSubdirectory("report");
            string[] required=[app.Entry,"AI-Suite-CLI.exe",".suite-runtime-31411/Scripts/python.exe",
                "qwen4-stack/suite-mcp.py","qwen4-stack/suite-settings.json"];
            var package=required.ToDictionary(key=>key,_=>"fixture");
            package["Start-AI-Suite.py"]="missing";
            foreach(var key in required.Append("Stop-AI-Suite.ps1")){
                var file=Safe.Child(root.FullName,key);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file,"private fixture");
            }
            var fixture=after with{Root=root.FullName,Bundle=after.Bundle with{Files=package}};
            string text=SuitePathReport.Render(fixture);
            check(required.All(key=>text.Contains(Safe.Child(root.FullName,key))));
            check(text.Contains("--mcp")&&!text.Contains("private fixture")&&!text.Contains("Start-AI-Suite.py")&&!text.Contains("Stop-AI-Suite.ps1"));
            string path=Path.Combine(home.FullName,"Manuelle-Pfade.txt");
            SuitePathReport.Save(home.FullName,text);
            SuitePathReport.Save(home.FullName,text+"updated");
            check(File.ReadAllText(path)==text+"updated");
            string alias=Path.Combine(home.FullName,"linked.txt");
            check(CreateHardLink(alias,path,IntPtr.Zero));
            reject(()=>SuitePathReport.Save(home.FullName,text));
            check(File.ReadAllText(alias)==text+"updated"&&File.ReadAllText(path)==text+"updated");
            File.Delete(alias);
            File.WriteAllText(path,"user notes");
            reject(()=>SuitePathReport.Save(home.FullName,text));
            check(File.ReadAllText(path)=="user notes"&&home.GetFiles().Length==1);
            File.Delete(Safe.Child(root.FullName,app.Entry));
            reject(()=>SuitePathReport.Render(fixture));
        }finally{sample.Delete(true);}
        var temp=Directory.CreateTempSubdirectory("suite-empty-");
        try{
            check(SuiteInstall.Available(temp.FullName));
            var nested=temp.CreateSubdirectory("empty");
            try{check(!SuiteInstall.Available(temp.FullName));}finally{nested.Delete();}
        }finally{temp.Delete();}
    }
}
