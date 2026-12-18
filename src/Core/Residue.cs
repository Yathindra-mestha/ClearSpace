using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using Microsoft.VisualBasic.FileIO;
using System.Runtime.InteropServices;

namespace ClearSpace;

internal record Residue(InstalledApp App,string Kind,string Target,RegistryHive Hive=default,RegistryView View=default)
{
    public bool Picked {get;set;}
    public string Location => Kind=="Registry" ? $"{Hive} ({View})\\{Target}" : Target;
    public static string Backups => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ClearSpace","RegistryBackups");

    static bool Valid(string part) => part.Length>=3 && part==part.Trim() &&
        part.IndexOfAny(Path.GetInvalidFileNameChars())<0 && !part.Contains("..") && !part.EndsWith('.');

    public static List<Residue> Find(InstalledApp app,List<InstalledApp> current)
    {
        var result=new List<Residue>();
        if(!Valid(app.Name) || current.Any(a=>a.Id==app.Id || a.Name.Equals(app.Name,StringComparison.OrdinalIgnoreCase))) return result;
        if(new[]{"Microsoft","Windows","Classes","Policies","Clients","RegisteredApplications","Google","Adobe","ClearSpace","Mozilla","Valve","Intel","NVIDIA Corporation","Wow6432Node","Services","Apple","Oracle","Python","JavaSoft","ODBC"}.Contains(app.Name,StringComparer.OrdinalIgnoreCase)) return result;
        foreach(var path in AppRemoval.Leftovers(app,current))
            result.Add(new(app,"Folder",path));
        foreach(var root in new[]{Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolder.ApplicationData,Environment.SpecialFolder.CommonApplicationData})
        {
            var parent=Environment.GetFolderPath(root);
            if(parent.Length==0) continue;
            foreach(var basePath in Valid(app.Publisher)?new[]{parent,Path.Combine(parent,app.Publisher)}:new[]{parent})
            {
                var folder=Path.Combine(basePath,app.Name);
                if(!AppRemoval.Dedicated(app,folder,current)) continue;
                foreach(var part in new[]{"Cache","Code Cache","GPUCache","Logs","Temp","Crashpad","DawnCache","ShaderCache","Settings","Config","Local State","Preferences","settings.json","config.json",app.Name+".ini"})
                {
                    var child=Path.Combine(folder,part);
                    if(result.Any(i=>i.Target==child) || (!File.Exists(child) && !Directory.Exists(child))) continue;
                    var attributes=File.GetAttributes(child);
                    if((attributes & (FileAttributes.System|FileAttributes.ReparsePoint))==0)
                        result.Add(new(app,attributes.HasFlag(FileAttributes.Directory)?"Folder":"File",child));
                }
            }
        }
        FindShortcuts(app,result);
        foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
        {
            if(hive==RegistryHive.CurrentUser && view==RegistryView.Registry32) continue;
            using var root=RegistryKey.OpenBaseKey(hive,view);
            var paths=new List<string>{@"Software\"+app.Name};
            if(Valid(app.Publisher) && !app.Publisher.Equals("Classes",StringComparison.OrdinalIgnoreCase) &&
                !app.Publisher.Equals("Policies",StringComparison.OrdinalIgnoreCase))
                paths.Add($@"Software\{app.Publisher}\{app.Name}");
            foreach(var path in paths)
            {
                try
                {
                    using var key=root.OpenSubKey(path);
                    if(key==null) continue;
                    // Never delete a registry tree based on its name alone.
                    if(!Path.IsPathFullyQualified(app.Folder) ||
                        app.Folder.TrimEnd('\\').Length<10 || !key.GetValueNames().Any(n=>
                        key.GetValue(n) is string s && (s.Trim('"').TrimEnd('\\')+"\\").StartsWith(app.Folder.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))) continue;
                    result.Add(new(app,"Registry",path,hive,view));
                }
                catch(Exception ex) when(ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) {}
            }
        }
        return result;
    }

    static void FindShortcuts(InstalledApp app,List<Residue> result)
    {
        if(!Path.IsPathFullyQualified(app.Folder) || app.Folder.StartsWith(@"\") ||
            !Path.GetFileName(app.Folder.TrimEnd('\\')).Equals(app.Name,StringComparison.OrdinalIgnoreCase)) return;
        var prefix=Path.GetFullPath(app.Folder).TrimEnd('\\')+"\\";
        var type=Type.GetTypeFromProgID("WScript.Shell");
        if(type==null) return;
        object? shell=null;
        try
        {
            shell=Activator.CreateInstance(type);
            if(shell==null) return;
            foreach(var location in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.CommonDesktopDirectory,
                Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms,Environment.SpecialFolder.Startup})
            {
                var root=Environment.GetFolderPath(location);
                if(root.Length==0) continue;
                foreach(var parent in new[]{root,Path.Combine(root,app.Name)})
                {
                    var path=Path.Combine(parent,app.Name+".lnk");
                    if(!File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0 ||
                       (File.GetAttributes(parent)&FileAttributes.ReparsePoint)!=0) continue;
                    object link=((dynamic)shell).CreateShortcut(path);
                    try
                    {
                        string target=((dynamic)link).TargetPath;
                        if(Path.IsPathFullyQualified(target) && Path.GetFullPath(target).StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
                            result.Add(new(app,"Shortcut",path));
                    }
                    finally { Marshal.ReleaseComObject(link); }
                }
            }
        }
        catch(COMException) { }
        finally { if(shell!=null) Marshal.ReleaseComObject(shell); }
    }

    public void Remove(List<InstalledApp> current)
    {
        if(!Find(App,current).Any(x=>x.Location==Location && x.Kind==Kind))
            throw new IOException("Item changed. Scan again.");
        if(Kind=="Folder") { AppRemoval.Recycle(Target); return; }
        if(Kind is "Shortcut" or "File")
        {
            FileSystem.DeleteFile(Target,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin,UICancelOption.ThrowException);
            return;
        }
        Directory.CreateDirectory(Backups);
        var file=Path.Combine(Backups,Guid.NewGuid().ToString("N")+".reg");
        var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"reg.exe"))
            {UseShellExecute=false,CreateNoWindow=true};
        start.ArgumentList.Add("export");
        start.ArgumentList.Add((Hive==RegistryHive.CurrentUser?"HKCU":"HKLM")+"\\"+Target);
        start.ArgumentList.Add(file);
        start.ArgumentList.Add(View==RegistryView.Registry32?"/reg:32":"/reg:64");
        using var process=Process.Start(start)!;
        process.WaitForExit();
        if(process.ExitCode!=0 || new FileInfo(file).Length==0) throw new IOException("Registry backup failed.");
        using var root=RegistryKey.OpenBaseKey(Hive,View);
        root.DeleteSubKeyTree(Target);
    }
}
