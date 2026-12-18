using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace ClearSpace;
public partial class MainWindow : Window
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    Options options;
    List<Group> junk=[];
    bool personal;
    bool scanning;
    internal MainWindow(Options initial)
    {
        InitializeComponent();
        SourceInitialized+=(_,_)=>{
            int dark=1;
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle,20,ref dark,4);
        };
        options=initial;
        if(File.Exists(Options.Report)) Status.Text=File.ReadAllText(Options.Report);
    }
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if(scanning || appPanel?.IsWorking==true) e.Cancel=true;
        base.OnClosing(e);
    }
    CancellationTokenSource? active;
    List<Group> shown=[];
    bool duplicates;
    void StopScan(object sender,RoutedEventArgs e)
    {
        active?.Cancel();
        Stop.IsEnabled=false;
        Hint.Text="Stopping scan…";
    }
    void Working(bool value)
    {
        scanning=value;
        Back.IsEnabled=SkippedButton.IsEnabled=!value;
        TopBar.IsEnabled=ResultsPanel.IsEnabled=ToolsBar.IsEnabled=Bulk.IsEnabled=!value;
        Remove.IsEnabled=false;
        Scan.Visibility=active!=null?Visibility.Collapsed:Visibility.Visible;
        Scan.IsEnabled=!value;
        Stop.Visibility=active!=null?Visibility.Visible:Visibility.Collapsed;
        Stop.IsEnabled=true;
        Busy.Visibility=value?Visibility.Visible:Visibility.Hidden;
        Busy.IsIndeterminate=value;
        if(!value) UpdateSelection();
    }
    async void Check(object sender,RoutedEventArgs e) => await Run(false);
    async void Personal(object sender,RoutedEventArgs e) => await Run(true,sender==Copies);
    void Return(object sender,RoutedEventArgs e) => Display(junk,false);
    async Task Run(bool files,bool copies=false)
    {
        if(appPanel?.IsWorking==true) return;
        ShowSection(copies?Copies:files?Review:Scan);
        using var source=new CancellationTokenSource();
        active=source;
        Working(true);
        Bulk.Visibility=Visibility.Collapsed;
        TitleText.Text=copies?"Comparing possible copies…":files?"Finding old files…":"Scanning temporary files and caches…";
        Hint.Text=files?"Checking local documents, desktop, media and downloads.":"Looking for temporary files and known caches.";
        Groups.ItemsSource=null;
        Empty.Visibility=Visibility.Collapsed;
        try
        {
            var scanner=new Scanner(source.Token);
            IProgress<string> progress=new Progress<string>(s=>{ if(active==source && !source.IsCancellationRequested) Hint.Text=s; });
            var results=await Task.Run(()=>
            {
                if(files) return scanner.Personal(copies,progress);
                var groups=scanner.Junk(options.Prefetch);
                progress.Report("Checking which files Windows can remove…");
                Parallel.ForEach(groups.SelectMany(g=>g.Files),
                    new ParallelOptions { MaxDegreeOfParallelism=4,CancellationToken=source.Token },
                    f=>f.Issue=FileRemoval.CheckAccess(f));
                return groups;
            });
            source.Token.ThrowIfCancellationRequested();
            if(!files) junk=results;
            Display(results,files,copies);
            if(files && !copies)
            {
                Status.Text=$"OS dates cannot confirm human use. {scanner.Uncertain:N0} inconsistent or pre-profile dates excluded.";
                if(scanner.DatesUnavailable)
                {
                    Status.Text+=" Some locations skipped because access tracking could not be verified.";
                    if(results.Count==0) Message.Text="No eligible files. Windows access tracking could not be verified for some locations.";
                }
            }
            if(scanner.Skipped>0) Status.Text+=$"   •   {scanner.Skipped} unreadable items";
        }
        catch(OperationCanceledException)
        {
            Display(shown,personal,duplicates);
            Status.Text="Scan stopped. Previous results restored. No files deleted.";
        }
        catch(Exception ex) { Display(shown,personal,duplicates); Status.Text=ex.Message; }
        finally { active=null; Working(false); }
    }
    sealed record Row(Group Group,Item File)
    {
        public string Source => Group.Keep!=null ? "Extra copy" : Group.Source;
        public string Folder => Path.GetDirectoryName(File.Path) ?? "";
    }
    List<Row> rows=[];
    List<Row> ready=[], blocked=[];
    bool showingSkipped;
    void ToggleSkipped(object sender,RoutedEventArgs e)=>ShowList(!showingSkipped);
    void ShowList(bool skipped)
    {
        showingSkipped=skipped;
        rows=skipped?blocked:ready;
        Groups.SelectedItem=null;
        Details.Visibility=Visibility.Collapsed;
        SkippedButton.Visibility=blocked.Count>0?Visibility.Visible:Visibility.Collapsed;
        SkippedButton.Content=skipped?"Back to results":$"View skipped ({blocked.Count:N0})";
        Reason.Visibility=skipped?Visibility.Visible:Visibility.Collapsed;
        Groups.Columns[0].Visibility=skipped?Visibility.Collapsed:Visibility.Visible;
        Groups.Columns[5].Visibility=skipped?Visibility.Collapsed:Visibility.Visible;
        Heading.Text=skipped?"Skipped files":duplicates?"Duplicates":personal?"Old files":"Cleanup";
        Bulk.Visibility=rows.Count>0 && !skipped?Visibility.Visible:Visibility.Collapsed;
        Search.Clear();
        Filter();
    }
    List<Row> visible=[];
    readonly HashSet<Item> marked=new(ReferenceEqualityComparer.Instance);
    long selectedBytes;
    AppsWindow? appPanel;
    void ManageApps(object sender,RoutedEventArgs e)
    {
        if(scanning || appPanel?.IsWorking==true) return;
        if(AppHost.Visibility==Visibility.Visible) { ShowSection(Scan); return; }
        AppHost.Content=appPanel??=new AppsWindow();
        ShowSection(Uninstaller);
    }

    void ShowSection(Button selected)
    {
        var apps=selected==Uninstaller;
        CleanupPanel.Visibility=apps?Visibility.Collapsed:Visibility.Visible;
        AppHost.Visibility=apps?Visibility.Visible:Visibility.Collapsed;
        foreach(var button in new[]{Scan,Review,Copies,Uninstaller})
        {
            button.ClearValue(BackgroundProperty);
            button.ClearValue(ForegroundProperty);
            button.ClearValue(FontWeightProperty);
        }
        selected.Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(86,222,193));
        selected.Foreground=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(16,38,34));
        selected.FontWeight=FontWeights.SemiBold;
    }
    void CreateDesktopShortcut(object sender, RoutedEventArgs e)
    {
        object? shell = null;
        object? shortcut = null;
        try
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!Directory.Exists(desktop) || Environment.ProcessPath is not string exe)
                throw new IOException("Could not locate the desktop or ClearSpace.exe.");
            var path = Path.Combine(desktop, "ClearSpace.lnk");
            if (File.Exists(path) && MessageBox.Show(this,
                "Replace the existing ClearSpace desktop shortcut with a shortcut to this version?",
                "ClearSpace", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;

            var type = Type.GetTypeFromProgID("WScript.Shell", true)!;
            shell = Activator.CreateInstance(type)!;
            shortcut = ((dynamic)shell).CreateShortcut(path);
            dynamic link = shortcut;
            link.TargetPath = exe;
            link.Arguments = "";
            link.WorkingDirectory = Path.GetDirectoryName(exe);
            link.IconLocation = exe + ",0";
            link.Description = "Open ClearSpace";
            link.WindowStyle = 1;
            link.Save();
            if (!File.Exists(path)) throw new IOException("Windows did not save the shortcut.");
            MessageBox.Show(this, "ClearSpace is now on your desktop.", "ClearSpace");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not create the desktop shortcut.\n" + ex.Message,
                "ClearSpace", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            if (shortcut != null) Marshal.ReleaseComObject(shortcut);
            if (shell != null) Marshal.ReleaseComObject(shell);
        }
    }

    void OpenTools(object sender,RoutedEventArgs e)
    {
        var b=(Button)sender;
        b.ContextMenu.PlacementTarget=b;
        b.ContextMenu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;
        b.ContextMenu.IsOpen=true;
    }
    void Display(List<Group> results,bool files,bool copies=false)
    {
        shown=results;
        personal=files;
        duplicates=copies;
        ready=[];
        blocked=[];
        foreach(var group in results)
            foreach(var file in group.Files)
                (file.Issue==null?ready:blocked).Add(new Row(group,file));
        marked.Clear();
        selectedBytes=0;
        foreach(var row in ready.Where(r=>r.File.Picked))
            if(marked.Add(row.File)) selectedBytes+=row.File.Bytes;
        Back.Visibility=files?Visibility.Visible:Visibility.Collapsed;
        Status.Text=copies?"Only extras are shown. Select a row to see the protected copy.":files?"Windows timestamps cannot prove when you last opened a file.":"Select a row for details. Locked or changed files are skipped.";
        if(blocked.Count>0) Status.Text=$"{blocked.Count:N0} skipped • "+string.Join("   ",blocked.GroupBy(r=>r.File.Issue).Select(g=>$"{g.Key} ({g.Count()})"));
        ShowList(false);
    }
    void FilterChanged(object sender,TextChangedEventArgs e)
    {
        if(Groups!=null) Filter();
    }
    void ResetSearch(object sender,RoutedEventArgs e)=>Search.Clear();
    void Filter()
    {
        var term=Search.Text.Trim();
        bool filtered=term.Length>0;
        Placeholder.Visibility=Search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        Reset.Visibility=Search.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
        All.Content=filtered?"Select visible":"Select All";
        visible=filtered?rows.Where(r=>r.File.Path.Contains(term,StringComparison.OrdinalIgnoreCase) ||
            r.Source.Contains(term,StringComparison.OrdinalIgnoreCase)).ToList():rows;
        Groups.ItemsSource=visible;
        Empty.Visibility=visible.Count==0?Visibility.Visible:Visibility.Collapsed;
        Message.Text=filtered?"No matching files.":blocked.Count>0?"No files ready. Choose View skipped for details.":personal?"No eligible personal files found.":"No cleanup files listed. Choose Scan Junk to scan.";
        TitleText.Text=$"{visible.Count:N0} {(duplicates?"extra copies":personal?"files older than 180 days":"files")}   •   {Scanner.Format(visible.Sum(r=>r.File.Bytes))}";
        UpdateSelection();
    }
    void InspectRow(object sender,SelectionChangedEventArgs e)
    {
        if(Groups.SelectedItem is not Row row) { Details.Visibility=Visibility.Collapsed; return; }
        Details.Visibility=Visibility.Visible;
        var f=row.File;
        FullPath.Text=f.Path;
        Dates.Text=$"Local time     Created   {f.Creation:yyyy-MM-dd HH:mm:ss}      Modified   {f.Modified:yyyy-MM-dd HH:mm:ss}      OS access   {f.Last:yyyy-MM-dd HH:mm:ss}";
        RemovalNote.Text=row.Group.Keep is Item keep?"Protected copy   "+keep.Path:row.Group.Effect;
    }
    void Locate(object sender,RoutedEventArgs e)
    {
        if(((Button)sender).DataContext is Row r) Launch("explorer.exe","/select,\""+r.File.Path+"\"");
    }
    void SelectAllFiles(object sender,RoutedEventArgs e)=>MarkAll(true);
    void ClearAllFiles(object sender,RoutedEventArgs e)=>MarkAll(false);
    void SetPicked(Item file,bool value)
    {
        file.Picked=value;
        if(value && marked.Add(file)) selectedBytes+=file.Bytes;
        if(!value && marked.Remove(file)) selectedBytes-=file.Bytes;
    }
    void MarkAll(bool value)
    {
        if(scanning) return;
        foreach(var r in value?visible:rows) SetPicked(r.File,value);
        Groups.Items.Refresh();
        UpdateSelection();
    }
    void PickChanged(object sender,RoutedEventArgs e)
    {
        if(sender is CheckBox box && box.DataContext is Row r)
        {
            SetPicked(r.File,box.IsChecked==true);
            Groups.SelectedItem=r;
            UpdateSelection();
        }
    }
    void UpdateSelection()
    {
        if(showingSkipped)
        {
            Remove.IsEnabled=false;
            Hint.Text="Close apps using these files, then scan again. Protected files stay untouched.";
            return;
        }
        int hidden=visible==rows || marked.Count==0?0:marked.Count-visible.Count(r=>r.File.Picked);
        Remove.IsEnabled=!scanning && marked.Count>0 && hidden==0;
        Hint.Text=hidden>0?$"{hidden:N0} selected outside search. Clear search to delete.":marked.Count==0?"No files selected":$"{marked.Count:N0} selected   •   {Scanner.Format(selectedBytes)}";
    }
    async void Clean(object sender,RoutedEventArgs e)
    {
        var selected=shown.Select(g=>g with {Files=g.Files.Where(f=>f.Picked).ToList()})
            .Where(g=>g.Files.Count>0).ToList();
        int count=selected.Sum(g=>g.Files.Count);
        if(count==0 || scanning || !Remove.IsEnabled) return;
        if(duplicates && selected.Any(g=>g.Keep==null || g.Digest==null))
        {
            MessageBox.Show(this,"Could not identify the protected copy. Please scan again.");
            return;
        }
        if(!ConfirmRemoval(selected,count)) return;
        Working(true);
        TitleText.Text="Removing selected files…";
        try
        {
            var scanner=new Scanner();
            Hint.Text=duplicates?"Verifying protected copies and selected extras…":"Checking for locked or changed files…";
            var progress=new Progress<string>(s=>Hint.Text=s);
            var result=personal ? await scanner.RecycleAsync(selected,progress) : await Task.Run(()=>scanner.Clean(selected,progress));
            foreach(var file in selected.SelectMany(g=>g.Files).Where(f=>!f.Removed))
                file.Issue??="Could not recycle";
            foreach(var g in shown)
            {
                g.Files.RemoveAll(f=>f.Removed || f.Issue=="No longer found");
                foreach(var f in g.Files) f.Picked=false;
            }
            shown.RemoveAll(g=>g.Files.Count==0);
            Display(shown,personal,duplicates);
            Status.Text=$"{result.count:N0} files {(personal?"sent to Recycle Bin":"deleted")} • {Scanner.Format(result.bytes)} • {scanner.Skipped:N0} skipped this run";
            if(blocked.Count>0)
                Status.Text+="   •   "+string.Join(", ",blocked.GroupBy(r=>r.File.Issue).Select(g=>$"{g.Key} ({g.Count()})"))+"   •   View skipped for reasons";
        }
        catch(Exception ex)
        {
            foreach(var group in shown)
            {
                group.Files.RemoveAll(f=>f.Removed);
                foreach(var file in group.Files) file.Picked=false;
            }
            shown.RemoveAll(g=>g.Files.Count==0);
            Display(shown,personal,duplicates);
            Status.Text="Cleanup interrupted. Scan again to refresh the list. "+ex.Message;
        }
        finally { Working(false); }
    }
    bool ConfirmRemoval(List<Group> selected,int count)
    {
        var dialog=Dialog("ClearSpace",510,355);
        dialog.Icon=Icon;
        dialog.ResizeMode=ResizeMode.NoResize;
        dialog.SourceInitialized+=(_,_)=>{
            int dark=1;
            DwmSetWindowAttribute(new WindowInteropHelper(dialog).Handle,20,ref dark,4);
        };
        var panel=new DockPanel{Margin=new Thickness(22)};
        dialog.Content=panel;
        void Line(string text,int size)
        {
            var label=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=size,Margin=new Thickness(0,0,0,10)};
            DockPanel.SetDock(label,Dock.Top);
            panel.Children.Add(label);
        }
        Line(personal?"Move selected files to the Recycle Bin?":"Permanently delete selected files?",19);
        Line($"{count:N0} files   •   {Scanner.Format(selected.Sum(g=>g.Bytes))}",15);
        Line(duplicates?"One protected copy stays in each group.":personal?
            "Windows dates alone cannot tell you if these files are still needed.":
            "This skips the Recycle Bin. Deleted caches may need to rebuild.",13);
        var bar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};
        DockPanel.SetDock(bar,Dock.Bottom);
        panel.Children.Add(bar);
        var cancel=new Button{Content="Cancel",IsCancel=true};
        var accept=new Button{Content=personal?"Move to Recycle Bin":"Delete permanently",Background=System.Windows.Media.Brushes.Firebrick};
        accept.Click+=(_,_)=>dialog.DialogResult=true;
        bar.Children.Add(cancel);
        bar.Children.Add(accept);
        var paths=new ListBox{Background=Background,Foreground=Foreground,BorderThickness=new Thickness(0),
            ItemsSource=selected.SelectMany(g=>g.Files).Select(f=>f.Path).ToList()};
        panel.Children.Add(paths);
        dialog.Loaded+=(_,_)=>cancel.Focus();
        return dialog.ShowDialog()==true;
    }
    Window Dialog(string title,int width,int height) => new Window{Owner=this,Title=title,Width=width,Height=height,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontSize=14,Background=Background,Foreground=Foreground};
    void Settings(object sender,RoutedEventArgs e)
    {
        var dialog=Dialog("Schedule & settings",454,400);
        dialog.Icon=Icon;
        dialog.ResizeMode=ResizeMode.NoResize;
        dialog.SizeToContent=SizeToContent.Height;
        dialog.SourceInitialized+=(_,_)=>{
            int dark=1;
            DwmSetWindowAttribute(new WindowInteropHelper(dialog).Handle,20,ref dark,4);
        };
        var panel=new SchedulePanel(options);
        dialog.Content=panel;
        panel.Save.Click+=(_,_)=>{
            int frequency=panel.Frequency.SelectedIndex;
            var time=frequency==0 ? options.Time : panel.Time.Text;
            if(!TimeSpan.TryParseExact(time,@"hh\:mm",CultureInfo.InvariantCulture,out _))
            {
                panel.Error.Text="Enter a local time in 24-hour format, like 18:30.";
                panel.Error.Visibility=Visibility.Visible;
                panel.Time.Focus();
                return;
            }
            try
            {
                var updated=new Options(frequency,time,panel.Day.SelectedIndex,panel.Prefetch.IsChecked==true);
                updated.Save();
                options=updated;
                junk=[];
                Display(junk,false);
                Status.Text="Settings saved. Automatic cleanup • "+panel.Frequency.SelectedItem;
                dialog.Close();
            }
            catch(Exception ex){panel.Error.Text="Could not save settings. "+ex.Message; panel.Error.Visibility=Visibility.Visible;}
        };
        dialog.ShowDialog();
    }
    void Launch(string name,string args)
    {
        try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(name=="explorer.exe"?Environment.SpecialFolder.Windows:Environment.SpecialFolder.System),name),args){UseShellExecute=true}); }
        catch(Exception ex){MessageBox.Show(ex.Message);}
    }
    void Bin(object sender,RoutedEventArgs e)=>Launch("explorer.exe","shell:RecycleBinFolder");
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern int SHEmptyRecycleBin(IntPtr hwnd,string? root,uint flags);
    void EmptyBin(object sender,RoutedEventArgs e)
    {
        if(MessageBox.Show(this,"Permanently empty the Recycle Bin on all drives?","Empty Recycle Bin",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)
            Status.Text=SHEmptyRecycleBin(new WindowInteropHelper(this).Handle,null,1)==0?"Recycle Bin emptied.":"Could not empty the Recycle Bin or it was already empty.";
    }
    void Updates(object sender,RoutedEventArgs e)
    {
        Status.Text="In Disk Cleanup, choose Clean up system files, then Windows Update Cleanup if available.";
        Launch("cleanmgr.exe","");
    }
}
