using System;
using System.Windows;
using System.Reflection;
using ClearSpace;
class Smoke {
[STAThread] static void Main() {
var app=new App();
app.InitializeComponent();
var options=Activator.CreateInstance(typeof(App).Assembly.GetType("ClearSpace.Options"),0,"18:00",1,false);
foreach(var type in new[]{typeof(MainWindow),typeof(SchedulePanel),typeof(AppsWindow)}) {
var control=(FrameworkElement)Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,type==typeof(AppsWindow)?null:new[]{options},null);
control.Measure(new Size(1000,700));
void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
if(control is MainWindow main){
 var button=(System.Windows.Controls.Button)main.FindName("Uninstaller");
 var host=(System.Windows.Controls.ContentControl)main.FindName("AppHost");
 var cleanup=(FrameworkElement)main.FindName("CleanupPanel");
 button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
 Check(host.Content is AppsWindow embedded && Window.GetWindow(embedded)==main && cleanup.Visibility==Visibility.Collapsed,"uninstaller embedded in main window");
 button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
 Check(cleanup.Visibility==Visibility.Visible && host.Visibility==Visibility.Collapsed,"back to cleanup");
}
if(control is SchedulePanel sp){
 var frequency=(System.Windows.Controls.ListBox)sp.FindName("Frequency");
 var weekly=(FrameworkElement)sp.FindName("Weekly");
 var clock=(FrameworkElement)sp.FindName("Clock");
 Check(clock.Visibility==Visibility.Collapsed,"Off hides time");
 frequency.SelectedIndex=1;
 Check(weekly.Visibility==Visibility.Collapsed && clock.Visibility==Visibility.Visible,"Daily layout");
 frequency.SelectedIndex=2;
 Check(weekly.Visibility==Visibility.Visible,"Weekly layout");
}
if(control is AppsWindow win){
 var flags=BindingFlags.Instance|BindingFlags.NonPublic;
 var t=typeof(App).Assembly.GetType("ClearSpace.InstalledApp");
 var demo=Activator.CreateInstance(t,"Demo","Demo App","Publisher","1",123L,"Unknown","","","",Environment.SystemDirectory+@"\shell32.dll,0");
 var list=(System.Collections.IList)type.GetField("apps",flags).GetValue(win);
 list.Add(demo);
 var search=(System.Windows.Controls.TextBox)win.FindName("Query");
 var grid=(System.Windows.Controls.DataGrid)win.FindName("Apps");
 search.Text="PUB";
 Check(grid.Items.Count==1,"publisher search");
 grid.SelectedIndex=0;
 Check(((FrameworkElement)win.FindName("Remove")).IsEnabled,"selection enables uninstall");
 search.Text="other";
 Check(grid.Items.Count==0 && !((FrameworkElement)win.FindName("Remove")).IsEnabled,"search clears selection");
 Check(new AppLogo().Convert(demo,null,null,null) is System.Windows.Media.Imaging.BitmapSource,"Windows icon extraction");
 type.GetMethod("Switch",flags).Invoke(win,new object[]{true});
 Check(((FrameworkElement)win.FindName("ReviewPanel")).Visibility==Visibility.Visible,"leftovers tab");
}
Console.WriteLine("PASS "+type.Name);
}
}}
