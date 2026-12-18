using System.Windows.Controls;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace ClearSpace;

public partial class AppsWindow : Window
{
    List<InstalledApp> apps = [];
    bool busy;
    readonly HashSet<InstalledApp> pending = [];
    readonly System.Windows.Threading.DispatcherTimer watcher=new(){Interval=TimeSpan.FromSeconds(3)};
    int remainingChecks;

    public AppsWindow()
    {
        InitializeComponent();
        Switch(false);
        Loaded += Refresh;
        Closed += (_,_)=>watcher.Stop();
        watcher.Tick += async (_,_)=>{
            if(busy) return;
            if(pending.Count==0 || remainingChecks--<=0){watcher.Stop();return;}
            watcher.Stop();
            try
            {
                var latest=await Task.Run(InstalledApp.Read);
                if(busy || !IsLoaded) return;
                if(!pending.Any(app=>latest.All(a=>a.Id!=app.Id))) return;
                Reload([]);
            }
            catch(Exception ex){Summary.Text=Report.Text=ex.Message;}
            finally {if(IsLoaded && pending.Count>0) watcher.Start();}
        };
        Closing += (_, e) => e.Cancel = busy;
    }

    void Filter(object sender, RoutedEventArgs e)
    {
        var query = Query.Text.Trim();
        Apps.ItemsSource = apps.Where(a => (a.Name+" "+a.Publisher).Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        Selection(sender,e);
    }

    void Selection(object sender, RoutedEventArgs e)
    {
        int n = Apps.SelectedItems.Count;
        Remove.IsEnabled = n > 0;
        ForceButton.IsEnabled = n == 1;
        Folder.IsEnabled = n == 1 && Apps.SelectedItem is InstalledApp a && Directory.Exists(a.Folder);
        Summary.Text = $"{Apps.Items.Count} apps   •   " + (n == 0 ? "Use Ctrl or Shift to select multiple apps." : $"{n} selected");
    }

    void Launch(string target)
    {
        try { Process.Start(new ProcessStartInfo(target){UseShellExecute=true}); }
        catch(Exception ex) { Summary.Text=ex.Message; }
    }

    void WindowsApps(object sender,RoutedEventArgs e) => Launch("ms-settings:appsfeatures");
    void OpenFolder(object sender,RoutedEventArgs e)
    {
        if(Apps.SelectedItem is InstalledApp app && Directory.Exists(app.Folder)) Launch(app.Folder);
    }

    void Refresh(object sender,RoutedEventArgs e) => Reload([]);

    void Uninstall(object sender,RoutedEventArgs e)
    {
        var selected=Apps.SelectedItems.Cast<InstalledApp>().ToArray();
        if(selected.Length==0) return;
        var names=string.Join("\n",selected.Select(a=>a.Name+"  "+a.Version));
        var review=new Window{Owner=this,Title="Confirm uninstall",Width=440,Height=330,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground,Icon=Icon};
        var panel=new DockPanel{Margin=new Thickness(18)};
        review.Content=panel;
        var label=new TextBlock{Text=$"Uninstall {selected.Length} selected apps? Some uninstallers may remove data without asking again.",
            TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};
        DockPanel.SetDock(label,Dock.Top);
        panel.Children.Add(label);
        var bar=new StackPanel{Orientation=Orientation.Horizontal,
            HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
        DockPanel.SetDock(bar,Dock.Bottom);
        panel.Children.Add(bar);
        bar.Children.Add(new Button{Content="Cancel",IsCancel=true});
        var start=new Button{Content="Uninstall"};
        start.Click+=(_,_)=>review.DialogResult=true;
        bar.Children.Add(start);
        panel.Children.Add(new TextBox{Text=names,IsReadOnly=true,Background=Background,Foreground=Foreground,
            TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(8)});
        if(review.ShowDialog()==true) Reload(selected);
    }

    bool ConfirmFolder(string title,string message,string folder) =>
        MessageBox.Show(this,message+"\n\n"+folder+"\n\nThis includes all files inside. Move to the Recycle Bin?",
            title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;

    async void ForceRemove(object sender,RoutedEventArgs e)
    {
        if(busy || Apps.SelectedItem is not InstalledApp app) return;
        try
        {
            if(app.Msi!="" || AppRemoval.InstallFolder(app,apps) is not string folder)
            {
                MessageBox.Show(this,"Force removal requires a dedicated folder named exactly like the app under Program Files or LocalAppData\\Programs. Use normal uninstall for MSI or shared apps.","Force uninstall unavailable");
                return;
            }
            if(!ConfirmFolder("Force uninstall", $"Close {app.Name} first. This bypasses its uninstaller and removes its app listing. Services and shortcuts may remain.",folder)) return;
            busy=true;
            Layout.IsEnabled=false;
            Summary.Text="Removing "+app.Name+"...";
            await Task.Run(()=>AppRemoval.Force(app,folder));
            pending.Add(app);
        }
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Force uninstall incomplete");}
        finally {busy=false; Layout.IsEnabled=true;}
        Reload([]);
    }

    readonly HashSet<InstalledApp> removed=[];
    List<Residue> found=[];
    void ShowPrograms(object sender,RoutedEventArgs e)=>Switch(false);
    void ShowRemains(object sender,RoutedEventArgs e)=>Switch(true);

    void Switch(bool review)
    {
        ProgramPanel.Visibility=review?Visibility.Collapsed:Visibility.Visible;
        ReviewPanel.Visibility=review?Visibility.Visible:Visibility.Collapsed;
        var active=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(33,75,80));
        Programs.ClearValue(BackgroundProperty);
        Remains.ClearValue(BackgroundProperty);
        (review?Remains:Programs).Background=active;
    }

    void PickAll(object sender,RoutedEventArgs e)=>Pick(true);
    void PickNone(object sender,RoutedEventArgs e)=>Pick(false);
    void Pick(bool value)
    {
        foreach(var item in found) item.Picked=value;
        Items.Items.Refresh();
    }

    void Backups(object sender,RoutedEventArgs e)
    {
        if(Directory.Exists(Residue.Backups)) Launch(Residue.Backups);
        else Report.Text="No registry backups yet.";
    }

    async void CleanRemains(object sender,RoutedEventArgs e)
    {
        var chosen=found.Where(i=>i.Picked).ToList();
        if(chosen.Count==0){Report.Text="Select items to remove.";return;}
        if(MessageBox.Show(this,$"Remove {chosen.Count} items? Entire folders go to the Recycle Bin. Selected registry keys and their subkeys will be deleted after backup.",
            "Confirm removal",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        busy=true;
        Layout.IsEnabled=false;
        int count=0;
        string error="";
        try
        {
            foreach(var item in chosen)
            {
                Report.Text="Removing "+item.Location;
                try { await Task.Run(()=>item.Remove(InstalledApp.Read())); count++; }
                catch(Exception ex){error=ex.Message;}
            }
            apps=await Task.Run(InstalledApp.Read);
            await ReviewLeftovers();
            Report.Text=$"{count} removed, {chosen.Count-count} skipped. "+error;
        }
        catch(Exception ex){Report.Text=ex.Message;}
        finally {busy=false;Layout.IsEnabled=true;}
    }

    async Task ReviewLeftovers()
    {
        bool show=false;
        foreach(var app in pending.ToArray())
        {
            if(apps.Any(a=>a.Id==app.Id)) continue;
            removed.Add(app);
            pending.Remove(app);
            show=true;
        }
        if(show) Switch(true);
        Report.Text="Looking for leftovers...";
        found=await Task.Run(()=>removed.SelectMany(a=>Residue.Find(a,apps)).DistinctBy(i=>i.Location,StringComparer.OrdinalIgnoreCase).ToList());
        Items.ItemsSource=found;
        Remains.Content=$"Leftovers ({found.Count})";
        Report.Text=removed.Count==0?"Uninstall an app to check for leftovers.":found.Count==0?"No matching leftovers found.":$"{found.Count} possible leftovers";
    }
    async void Reload(InstalledApp[] queue)
    {
        if(busy) return;
        busy=true;
        Layout.IsEnabled=false;
        Summary.Text="Reading installed apps...";
        try
        {
            int completed=0;
            foreach(var app in queue)
            {
                Summary.Text="Waiting for "+app.Name+"...";
                using var process=Process.Start(app.Uninstaller()) ?? throw new InvalidOperationException("Could not start the uninstaller.");
                pending.Add(app);
                await process.WaitForExitAsync();
                apps=await Task.Run(InstalledApp.Read);
                if(apps.Any(a=>a.Id==app.Id))
                {
                    remainingChecks=40;
                    watcher.Start();
                    break;
                }
                completed++;
            }
            if(queue.Length==0) apps=await Task.Run(InstalledApp.Read);
            await ReviewLeftovers();
            Filter(this,new RoutedEventArgs());
            if(queue.Length>0) Summary.Text=$"{completed} of {queue.Length} no longer listed."+
                (completed<queue.Length?" Queue stopped. Refresh if setup is still running.":"");
        }
        catch(Exception ex)
        {
            var message=ex.Message;
            if(queue.Length>0 && pending.Count>0)
            {
                try
                {
                    apps=await Task.Run(InstalledApp.Read);
                    await ReviewLeftovers();
                }
                catch(Exception scanError){message+=" "+scanError.Message;}
            }
            Filter(this,new RoutedEventArgs());
            Summary.Text=Report.Text=message;
        }
        finally { busy=false; Layout.IsEnabled=true; }
    }
}
