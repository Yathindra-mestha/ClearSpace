using System.IO;
using System.Text.Json;
using System.Globalization;

namespace ClearSpace;

record Options(int Frequency=0, string Time="18:00", int Day=1, bool Prefetch=false)
{
    static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ClearSpace");
    static string FileName => Path.Combine(Folder,"settings.json");
    public static string Report => Path.Combine(Folder,"last-run.txt");
    public static Options Load() => File.Exists(FileName) ?
        JsonSerializer.Deserialize<Options>(File.ReadAllText(FileName)) ?? new() : new();

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        if (Frequency!=0 || Load().Frequency!=0) Register();
        File.WriteAllText(FileName,JsonSerializer.Serialize(this));
    }

    void Register()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
        service.Connect();
        dynamic folder = service.GetFolder("\\");
        var name = "ClearSpace cleanup " + System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
        if (Frequency==0)
        {
            try { folder.DeleteTask(name,0); }
            catch (Exception e) when (e.HResult==unchecked((int)0x80070002)) {}
            return;
        }
        dynamic task = service.NewTask(0);
        task.Settings.StartWhenAvailable=true;
        task.Settings.DisallowStartIfOnBatteries=false;
        task.Settings.StopIfGoingOnBatteries=false;
        dynamic trigger=task.Triggers.Create(Frequency==1?2:3);
        if(Frequency==2) trigger.DaysOfWeek=(short)(1<<Day);
        var start=DateTime.Today.Add(TimeSpan.ParseExact(Time,@"hh\:mm",CultureInfo.InvariantCulture));
        if(start<=DateTime.Now) start=start.AddDays(1);
        trigger.StartBoundary=start.ToString("yyyy-MM-ddTHH:mm:ss",CultureInfo.InvariantCulture);
        dynamic action=task.Actions.Create(0);
        action.Path=Environment.ProcessPath!;
        action.Arguments="--scheduled";
        folder.RegisterTaskDefinition(name,task,6,null,null,3,null);
    }
}
