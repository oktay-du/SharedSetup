using System.Diagnostics;
namespace SharedSetup;
static class NetworkPrereqs
{
    internal static void Ensure(IWin32Window owner){
        var missing=new List<string>();
        var shell=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"PowerShell","7","pwsh.exe");
        if(!File.Exists(shell))missing.Add("PowerShell 7 (Microsoft.PowerShell)");
        if(!File.Exists(Path.Combine(Environment.SystemDirectory,"OpenSSH","ssh.exe")))missing.Add("OpenSSH Client");
        if(!File.Exists(Path.Combine(Environment.SystemDirectory,"OpenSSH","sshd.exe")))missing.Add("OpenSSH Server");
        if(!HomeInstall.Ready()||!File.Exists(Network.FileAt("component.json")))missing.Add("SharedSetup Network");
        var summary=missing.Count==0?"✓  SharedSetup Network · PowerShell 7 · OpenSSH":string.Join("\n",missing);
        if(MessageBox.Show(owner,summary+"\n\nNetzwerkdateien prüfen und fehlende Pakete lokal ergänzen? Windows kann eine Bestätigung verlangen. SSH-Zugang anschließend mit dem Gegen-PC prüfen.",
            "SharedSetup Network",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        if(!File.Exists(shell)){
            var winget=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WindowsApps","winget.exe");
            using var install=Process.Start(new ProcessStartInfo(winget,"install --id Microsoft.PowerShell --exact --source winget --interactive"){UseShellExecute=true});
        }
        if(missing.Any(x=>x.StartsWith("OpenSSH"))){
            var pi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe")){UseShellExecute=true,Verb="runas"};
            pi.ArgumentList.Add("-NoProfile");pi.ArgumentList.Add("-NoExit");pi.ArgumentList.Add("-Command");
            pi.ArgumentList.Add("$ErrorActionPreference='Stop'; foreach($name in 'OpenSSH.Client~~~~0.0.1.0','OpenSSH.Server~~~~0.0.1.0'){if((Get-WindowsCapability -Online -Name $name).State -ne 'Installed'){Add-WindowsCapability -Online -Name $name}}; Get-Service sshd");
            using var install=Process.Start(pi);
        }
        NetworkComponent.EnsureLocal();
        if(File.Exists(Network.FileAt("pair.json"))){
            using var p=Process.Start(new ProcessStartInfo(Network.FileAt("SharedSetup.exe"),"--network-agent"){UseShellExecute=false});
        }
        MessageBox.Show(owner,"SharedSetup Network  ✓\nSSH ·  Get-Service sshd\nPowerShell · pwsh --version\n\nDas Inventar wird beim nächsten Abgleich aktualisiert.");
    }
}
