using Microsoft.Win32;
using ClearSpace;

static void Check(bool ok,string label)
{
    if(!ok) throw new Exception(label);
    Console.WriteLine("PASS "+label);
}

if(args is ["--demo-uninstaller"]) return;
var demo=new InstalledApp("demo","Demo","","",0,"","",$"\"{Environment.ProcessPath}\" --demo-uninstaller","");
using(var process=System.Diagnostics.Process.Start(demo.Uninstaller())!)
    Check(process.WaitForExit(10000) && process.ExitCode==0,"launch and wait for normal demo uninstaller");
var name="ClearSpaceDemo"+Guid.NewGuid().ToString("N");
var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
var install=Path.Combine(local,"Programs",name);
var profile=Path.Combine(local,name);
var cache=Path.Combine(profile,"Cache");
var personal=Path.Combine(profile,"keep.txt");
var registration=InstalledApp.Root+"\\"+name;
using var user=Registry.CurrentUser;
Directory.CreateDirectory(install);
Directory.CreateDirectory(cache);
File.WriteAllText(Path.Combine(install,"demo.txt"),"demo");
File.WriteAllText(personal,"keep");
File.WriteAllText(Path.Combine(cache,"demo.log"),"demo");
using(var key=user.CreateSubKey(registration))
{
    key.SetValue("DisplayName",name);
    key.SetValue("InstallLocation",install+"\\");
    key.SetValue("UninstallString",Path.Combine(install,"missing.exe"));
}
var list=InstalledApp.Read();
var app=list.Single(a=>a.Name==name);
Check(AppRemoval.InstallFolder(app,list)==install,"dedicated folder");
Check(AppRemoval.Leftovers(app,list).Count==0,"installed app protected");
Check(AppRemoval.InstallFolder(app with {Folder=local},list)==null,"profile protected");
Check(AppRemoval.InstallFolder(app with {Name="Wrong"},list)==null,"mismatch blocked");
Check(AppRemoval.InstallFolder(app,[app with {Id="other",Folder=install+"\\child"}])==null,"shared folder protected");
Check(AppRemoval.InstallFolder(app with {Folder=""},list)==null,"missing location");
Check((app with {Msi=Guid.NewGuid().ToString("B")}).Uninstaller().Arguments.StartsWith("/x "),"MSI uninstall arguments");
try { app.Uninstaller(); throw new Exception("Missing executable accepted"); } catch(InvalidOperationException) {}
try { AppRemoval.Force(app,profile); throw new Exception("Wrong target accepted"); } catch(InvalidOperationException) {}
Check(Directory.Exists(install),"wrong target refused");
AppRemoval.Force(app,install);
Check(!Directory.Exists(install) && user.OpenSubKey(registration)==null,"force removal and unregister");
var leftovers=AppRemoval.Leftovers(app,InstalledApp.Read());
Check(leftovers.SequenceEqual(new[]{cache}),"only cache offered");
AppRemoval.Recycle(cache);
Check(!Directory.Exists(cache) && File.ReadAllText(personal)=="keep","recycle cache and retain personal file");
File.Delete(personal);
Directory.Delete(profile);
using var backups=user.OpenSubKey(@"Software\ClearSpace\UninstallBackups",true)!;
foreach(var id in backups.GetSubKeyNames())
{
    using(var backup=backups.OpenSubKey(id))
        if(backup?.GetValue("OriginalKey") as string != app.Id) continue;
    Check(true,"registration backed up");
    backups.DeleteSubKeyTree(id);
}
