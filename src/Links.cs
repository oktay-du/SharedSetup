using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace SharedSetup;

static class Links
{
    // IShellLinkW, in vtable order. Read the stored path without invoking Resolve.
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ILink
    {
        void GetPath([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count,IntPtr data,uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder value,int count);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)]string value);
        void GetWorkingDirectory([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder value,int count);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)]string value);
        void GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder value,int count);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)]string value);
        void GetHotkey(out ushort hotkey);
        void SetHotkey(ushort hotkey);
        void GetShowCmd(out int show);
        void SetShowCmd(int show);
        void GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int size,out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)]string path,int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)]string path,uint reserved);
        void Resolve(IntPtr window,uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)]string path);
    }
    static void WithLink(Action<ILink,IPersistFile> act){
        object obj=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"),true)!)!;
        try {act((ILink)obj,(IPersistFile)obj);}
        finally {Marshal.FinalReleaseComObject(obj);}
    }
    public static void Write(string path,string target,string options=""){
        WithLink((link,file)=>{
            link.SetPath(target);
            if(options.Length>0)link.SetArguments(options);
            link.SetWorkingDirectory(Path.GetDirectoryName(target)!);
            file.Save(path,true);
        });
    }
    public static void Check(string path,string target){
        WithLink((link,file)=>{
            file.Load(path,0);
            var raw=new StringBuilder(32768);
            var args=new StringBuilder(32768);
            link.GetPath(raw,raw.Capacity,IntPtr.Zero,4);
            link.GetArguments(args,args.Capacity);
            Safe.Check(Safe.Eq.Equals(raw.ToString(),target) && args.Length==0,"Foreign shortcut: "+path);
        });
    }
}
