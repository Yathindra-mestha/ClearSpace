using Microsoft.Win32;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace ClearSpace;

internal record InstalledApp(string Id, string Name, string Publisher, string Version,
    long Bytes, string Date, string Folder, string Command, string Msi, string DisplayIcon = "")
{
    public string Size => Bytes > 0 ? Scanner.Format(Bytes) : "Unknown";
    internal const string Root = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

    public static List<InstalledApp> Read()
    {
        var apps = new List<InstalledApp>();
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            if (hive == RegistryHive.CurrentUser && view == RegistryView.Registry32) continue;
            using var parent = RegistryKey.OpenBaseKey(hive, view);
            using var root = parent.OpenSubKey(Root);
            if (root == null) continue;
            foreach (var key in root.GetSubKeyNames())
            {
                try
                {
                    using var item = root.OpenSubKey(key);
                    if (item == null) continue;
                    string Get(string field) => item.GetValue(field)?.ToString()?.Trim() ?? "";
                    var name = Get("DisplayName");
                    var command = Get("UninstallString");
                    if (name == "" || (command == "" && Get("InstallLocation") == "") || Get("SystemComponent") == "1" ||
                        Get("NoRemove") == "1" || Get("ParentKeyName") != "" ||
                        Get("ReleaseType").Contains("Update", StringComparison.OrdinalIgnoreCase)) continue;
                    uint.TryParse(Get("EstimatedSize"), out var kb);
                    var date = DateTime.TryParseExact(Get("InstallDate"), "yyyyMMdd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var parsed) ? parsed.ToString("yyyy-MM-dd") : "Unknown";
                    var msi = Get("WindowsInstaller") == "1" && Guid.TryParse(key, out var guid)
                        ? guid.ToString("B") : "";
                    apps.Add(new($"{hive}/{view}/{key}", name, Get("Publisher"), Get("DisplayVersion"),
                        kb * 1024L, date, Get("InstallLocation").Trim('"'), command, msi, Get("DisplayIcon")));
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
            }
        }
        return apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public string? WinGetCode
    {
        get
        {
            var parts=Command.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            if(parts.Length!=4 || !(parts[0].Trim('"').Equals("winget",StringComparison.OrdinalIgnoreCase) ||
                parts[0].Trim('"').Equals("winget.exe",StringComparison.OrdinalIgnoreCase)) ||
                !parts[1].Equals("uninstall",StringComparison.OrdinalIgnoreCase) ||
                !parts[2].Equals("--product-code",StringComparison.OrdinalIgnoreCase)) return null;
            var code=parts[3].Trim('"');
            return code.Length>0 && char.IsAsciiLetterOrDigit(code[0]) &&
                code.All(c=>char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-') &&
                Id.EndsWith("/"+code,StringComparison.OrdinalIgnoreCase) ? code : null;
        }
    }

    public ProcessStartInfo Uninstaller(bool force=false)
    {
        if(WinGetCode is string code)
        {
            var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var exe=Path.Combine(local,@"Microsoft\WindowsApps\winget.exe");
            var start=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true};
            foreach(var arg in new[]{"uninstall","--product-code",code,"--exact","--disable-interactivity"})
                start.ArgumentList.Add(arg);
            if(force)
            {
                start.ArgumentList.Add("--force");
                start.ArgumentList.Add("--silent");
                var expected=Path.Combine(local,@"Microsoft\WinGet\Packages",code);
                if(Folder.TrimEnd('\\').Equals(expected,StringComparison.OrdinalIgnoreCase) &&
                    Directory.Exists(expected) && !File.GetAttributes(expected).HasFlag(FileAttributes.ReparsePoint))
                    start.ArgumentList.Add("--purge");
            }
            return start;
        }
        if (Msi != "")
            return new(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), "/x " + Msi + " /norestart"+(force?" /passive":""))
                {UseShellExecute=true};
        var quoted = Command.StartsWith('"');
        int end = quoted ? Command.IndexOf('"', 1) : Command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (end < 0) throw Unsupported();
        var path = quoted ? Command[1..end] : Command[..(end+4)];
        var args = Command[(end + (quoted ? 1 : 4))..].Trim();
        if (path.Length < 4 || !char.IsAsciiLetter(path[0]) || path[1..3] != @":\" ||
            !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(path) ||
            Path.GetFileNameWithoutExtension(path).ToLowerInvariant() is "cmd" or "powershell" or "pwsh" or "wscript" or "cscript" or "rundll32" or "mshta" or "msiexec")
            throw Unsupported();
        return new(path, args) { UseShellExecute = true, WorkingDirectory=Path.GetDirectoryName(path)! };
    }

    static Exception Unsupported() => new InvalidOperationException("Use Windows Apps for this uninstaller.");
}
