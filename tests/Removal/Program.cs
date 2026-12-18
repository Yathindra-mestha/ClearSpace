using Microsoft.Win32;
using ClearSpace;

static void Check(bool ok,string label)
{
    if(!ok) throw new Exception(label);
    Console.WriteLine("PASS "+label);
}

if(args is ["--demo-uninstaller",var demoId] && Guid.TryParseExact(demoId,"N",out _))
{
    Registry.CurrentUser.DeleteSubKey(InstalledApp.Root+@"\ClearSpaceNormal"+demoId);
    return;
}
var token=Guid.NewGuid().ToString("N");
var demoName="ClearSpaceNormal"+token;
using(var key=Registry.CurrentUser.CreateSubKey(InstalledApp.Root+"\\"+demoName))
{
    key.SetValue("DisplayName",demoName);
    key.SetValue("UninstallString",$"\"{Environment.ProcessPath}\" --demo-uninstaller {token}");
}
var normal=InstalledApp.Read().Single(a=>a.Name==demoName);
using(var process=System.Diagnostics.Process.Start(normal.Uninstaller())!)
    Check(process.WaitForExit(15000) && process.ExitCode==0 && !InstalledApp.Read().Any(a=>a.Id==normal.Id),"normal uninstall clears demo registration");
const string code="BrechtSanders.WinLibs.POSIX.MSVCRT_Microsoft.Winget.Source_8wekyb3d8bbwe";
var portable=normal with {Id="CurrentUser/Registry64/"+code,Command="winget uninstall --product-code "+code,
    Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Microsoft\WinGet\Packages",code)};
Check(portable.Uninstaller().ArgumentList.SequenceEqual(new[]{"uninstall","--product-code",code,"--exact","--disable-interactivity"}),"WinGet normal command");
Check(portable.Uninstaller(true).ArgumentList.Contains("--force"),"WinGet force command");
Check(!(portable with {Folder=Path.GetTempPath()}).Uninstaller(true).ArgumentList.Contains("--purge"),"no purge on unrelated folder");
Check((portable with {Command=portable.Command+" --other"}).WinGetCode==null,"unexpected flags rejected");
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
var config=Path.Combine(profile,"settings.json");
File.WriteAllText(config,"{}");
var testKey=@"Software\"+name;
using(var key=user.CreateSubKey(testKey))
{
    key.SetValue("InstallPath",install);
    using var child=key.CreateSubKey("Preferences");
    child.SetValue("Demo","BackupMarker");
}
var current=InstalledApp.Read();
var items=Residue.Find(app,current);
Check(items.Count==3 && items.Any(i=>i.Target==config),"settings, cache and registry identified");
Check(!Residue.Find(app,[app]).Any(),"reinstallation blocks cleanup");
var reg=items.Single(i=>i.Kind=="Registry" && i.Target==testKey);
try {reg.Remove([app]);throw new Exception("Reinstalled app was not protected");} catch(IOException) {}
Check(user.OpenSubKey(testKey)!=null,"reinstalled registry preserved");
var previous=Directory.Exists(Residue.Backups)?Directory.GetFiles(Residue.Backups).ToHashSet():new HashSet<string>();
reg.Remove(current);
var export=Directory.GetFiles(Residue.Backups,"*.reg").Except(previous).Single(f=>File.ReadAllText(f).Contains(name));
Check(user.OpenSubKey(testKey)==null && File.ReadAllText(export).Contains("BackupMarker"),"registry subtree exported before removal");
File.Delete(export);
items.Single(i=>i.Target==config).Remove(current);
Check(!File.Exists(config) && Directory.Exists(cache),"only selected file recycled");
items.Single(i=>i.Target==cache).Remove(current);
Check(Residue.Find(app,current).Count==0,"rescan clears removed items");
var desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
var shortcut=Path.Combine(desktop,name+".lnk");
dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
dynamic link=shell.CreateShortcut(shortcut);
link.TargetPath=Path.Combine(profile,"unrelated.exe");
link.Save();
Check(!Residue.Find(app,current).Any(i=>i.Target==shortcut),"unrelated shortcut excluded");
link.TargetPath=Path.Combine(install,"demo.exe");
link.Save();
var match=Residue.Find(app,current).Single(i=>i.Target==shortcut && i.Kind=="Shortcut");
match.Remove(current);
Check(!File.Exists(shortcut),"matched shortcut recycled");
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
