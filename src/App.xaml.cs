using System.Windows;
using System.IO;

namespace ClearSpace;
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool scheduled=e.Args.Contains("--scheduled");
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
