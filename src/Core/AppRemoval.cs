using Microsoft.Win32;
using Microsoft.VisualBasic.FileIO;
using System.IO;

namespace ClearSpace;

internal static class AppRemoval
{
    const StringComparison Ignore = StringComparison.OrdinalIgnoreCase;
    static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static readonly string[] Roots = [
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        Path.Combine(Local, "Programs")
    ];

    internal static bool Dedicated(InstalledApp app, string path, IEnumerable<InstalledApp> others)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\") || path.Contains("..")) return false;
        var dir = new DirectoryInfo(path);
        if (!dir.Exists || !dir.Name.Equals(app.Name, Ignore) || dir.Name.Length < 3 ||
            dir.Name.EndsWith('.') || dir.Name != dir.Name.Trim()) return false;
        if (new[] { "Microsoft", "WindowsApps", "Common Files", "Windows", "Programs", "Packages",
            "Internet Explorer", "Windows Defender", "Windows NT", "ModifiableWindowsApps", "dotnet",
            "Temp", "Application Data", "Google", "Adobe", "NVIDIA Corporation" }.Contains(dir.Name,StringComparer.OrdinalIgnoreCase)) return false;
        for (var p = dir; p != null; p = p.Parent)
            if ((p.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0 && p.Parent != null) return false;
        var prefix = dir.FullName.TrimEnd('\\') + "\\";
        if (AppContext.BaseDirectory.StartsWith(prefix, Ignore)) return false;
        return !others.Any(a => a.Id != app.Id && (a.Name.Equals(app.Name, Ignore) ||
            a.Command.Contains(prefix, Ignore) || (Path.IsPathFullyQualified(a.Folder) &&
            (Path.GetFullPath(a.Folder).TrimEnd('\\') + "\\").StartsWith(prefix, Ignore))));
    }

    public static string? InstallFolder(InstalledApp app, IEnumerable<InstalledApp> others)
    {
        if (!Dedicated(app, app.Folder, others)) return null;
        var dir = new DirectoryInfo(app.Folder);
        return Roots.Any(root => root.Equals(dir.Parent?.FullName, Ignore)) ? dir.FullName.TrimEnd('\\') : null;
    }

    public static List<string> Leftovers(InstalledApp app, List<InstalledApp> current)
    {
        var paths = new List<string>();
        if (current.Any(a => a.Id == app.Id) || app.Name.Length < 3 ||
            app.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return paths;
        if (InstallFolder(app,current) is string install) paths.Add(install);
        foreach (var root in new[]{Local, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)})
        {
            if (string.IsNullOrEmpty(root)) continue;
            var folder = Path.Combine(root,app.Name);
            if (!Dedicated(app,folder,current)) continue;
            foreach (var name in new[]{"Cache","Code Cache","GPUCache","Logs","Temp"})
            {
                var child = new DirectoryInfo(Path.Combine(folder,name));
                if (child.Exists && (child.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) == 0)
                    paths.Add(child.FullName);
            }
        }
        return paths;
    }

    public static void Recycle(string folder)
    {
        FileSystem.DeleteDirectory(folder, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
        if (Directory.Exists(folder)) throw new IOException("Folder is still present. Close the app and retry.");
    }

    public static void Force(InstalledApp app, string confirmed)
    {
        var current = InstalledApp.Read();
        if (!current.Contains(app) || app.Msi != "" || InstallFolder(app,current) != confirmed)
            throw new InvalidOperationException("App changed or folder is not eligible. Refresh the list.");
        var parts = app.Id.Split('/',3);
        using var hive = RegistryKey.OpenBaseKey(Enum.Parse<RegistryHive>(parts[0]),Enum.Parse<RegistryView>(parts[1]));
        using var parent = hive.OpenSubKey(InstalledApp.Root,true) ?? throw new UnauthorizedAccessException();
        using (var key = parent.OpenSubKey(parts[2],true) ?? throw new IOException("Registration changed."))
        {
            if (key.SubKeyCount != 0 || key.GetValue("WindowsInstaller")?.ToString()=="1")
                throw new InvalidOperationException("Complex registration. Use Windows Apps.");
            using var backup = Registry.CurrentUser.CreateSubKey(@"Software\ClearSpace\UninstallBackups\" + Guid.NewGuid().ToString("N"));
            backup.SetValue("OriginalKey",app.Id);
            using var values = backup.CreateSubKey("Values");
            foreach (var name in key.GetValueNames())
                values.SetValue(name,key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames)!,key.GetValueKind(name));
        }
        Recycle(confirmed);
        parent.DeleteSubKey(parts[2]);
    }
}
