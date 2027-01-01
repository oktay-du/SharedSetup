namespace SharedSetup;
record ReleaseItem(string Id,string Name,string Version,string Folder,string Url,string Hash){
    internal string Root=>Folder==@"C:\AI"?Folder:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs",Folder);
    // Root describes the pinned legacy package. Network installs explicitly pass the current destination.
    internal string InstallRoot=>ReleaseCatalog.Apps[Id].InstallFolder is string folder
        ?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs",folder):Root;
    internal static readonly ReleaseItem[] All=[
        new("dna","DNA Workbench Suite","2.1.10","DNA-Workbench-Suite","https://github.com/oktay-du/DNA-Workbench-Suite/releases/download/v2.1.10/dna-workbench-suite-2.1.10-x64.exe","C5623D6AD31C4E11AD99898F461056C01ED0C73ACA02783D455F96EEDF9547E0"),
        new("llm","LLM Autotune Bot","1.1.12","llm-autotune-bot","https://github.com/oktay-du/llm-autotune-bot/releases/download/v1.1.12/llm-autotune-bot-1.1.12-x64.exe","6D0C5603F7E757C019C5ED6CE619D57A28E6049BDC8CA54449783EBA8B411C04"),
        new("mining-fleet","Mining Fleet Suite","0.1.5","MiningFleet","https://github.com/oktay-du/Mining-Fleet-Suite/releases/download/v0.1.5/MiningFleet-0.1.5-x64.exe","54E3DAD2759AE1E766F664DED6ADDBB568131493EB67EF4BBE189906C9AF4241"),
        new("multitunneldl","MultiTunnelDL","0.8.42","MultiTunnelDL","https://github.com/oktay-du/MultiTunnelDL/releases/download/v0.8.42/MultiTunnelDL-0.8.42-x64.exe","336D0005A4A8FB72BFAFCB3418ED88DA91950A5E0633E62A50CA4D1CFCB1D4B7"),
        new("phi","Phi Silica RTX","1.2.16","phi-silica-rtx-app","https://github.com/oktay-du/phi-silica-rtx-app/releases/download/v1.2.16/phi-silica-rtx-app-1.2.16-x64.exe","FE9819E90F43370FA786DF2C26A83BAB0917F956D58D91C0E25F1A1F84005CA3"),
        new("suite","AI Suite","1.5.5","C:\\AI","https://github.com/oktay-du/AI-Suite/releases/download/v1.5.5/AI-Suite-1.5.5-x64.exe","969F8A72D0915825AC2460CB6847FD81259FD16260481B0D429861B2BFE20C2A")
    ];
}
