using System.Windows;
using System.IO;

namespace ClearSpace;
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Background cleanup stays in the signed-in user's normal session.
        bool scheduled=e.Args is ["--scheduled"];
        if(!scheduled)
        {
            using var identity=System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal=new System.Security.Principal.WindowsPrincipal(identity);
            if(!principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
                    {
                        UseShellExecute=true,
                        Verb="runas",
                        WorkingDirectory=AppContext.BaseDirectory
                    });
                }
                catch(System.ComponentModel.Win32Exception ex) when(ex.NativeErrorCode==1223) { }
                catch(Exception ex) { MessageBox.Show(ex.Message,"Could not start ClearSpace as administrator"); }
                Shutdown();
                return;
            }
        }
        try
        {
            var options=Options.Load();
            if(!scheduled) { new MainWindow(options).Show(); return; }
            if(options.Frequency!=0)
            {
                var scan=new Scanner();
                var result=scan.Clean(scan.Junk(options.Prefetch));
                File.WriteAllText(Options.Report,$"Last automatic cleanup • {DateTime.Now:g} • {result.count} removed • {Scanner.Format(result.bytes)} • {scan.Skipped} skipped");
            }
        }
        catch(Exception err) { if(!scheduled) MessageBox.Show(err.Message,"ClearSpace"); }
        Shutdown();
    }
}
