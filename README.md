# ClearSpace

ClearSpace is a Windows desktop tool for reviewing temporary files and app caches, finding duplicate files, and cleaning selected items.

## Download and run

Download [ClearSpace.exe](dist/v17/release/ClearSpace.exe). The app requires the .NET 8 Desktop Runtime for Windows x64.

1. Open ClearSpace. To add it to your desktop, choose **Tools > Create desktop shortcut**. Repeat after moving the executable or switching versions.
2. Choose **Scan Junk**, **Old files**, or **Duplicates**.
3. Review the files and their paths.
4. Select files or choose **Select All**.
5. Choose **Delete Selected** and confirm.

**Scan Junk** checks known Windows temporary folders, browser caches, graphics caches, and diagnostic files. Windows thumbnail data is preserved so Explorer previews remain available. Files Windows cannot open for deletion appear under **View skipped** with the reason.

**Duplicates** groups files by matching content and protects one copy in each group. Only extra copies appear for selection. Selected personal files go to the Recycle Bin. Cleanup files are permanently deleted after confirmation.

Old file dates come from Windows file timestamps. They do not prove when a person last opened a file. ClearSpace skips uncertain dates.

## Schedule cleanup

Open **Schedule & settings** to turn on a daily or weekly cleanup. Scheduled cleanup removes matching junk permanently while signed in. Personal files, duplicate files, and the Recycle Bin are excluded. Turn the schedule off before moving the application.

## Build from source

Requirements: Windows x64 and .NET 8 SDK.

```powershell
dotnet publish src/ClearSpace.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:EnableSingleFileAnalyzer=false -p:Version=17.0.0 -o dist/v17/release --source .
```

The icon source is in `src/Assets/Mark.xaml`. Rebuild its ICO with:

```powershell
powershell.exe -NoProfile -STA -File src/Assets/BuildIcon.ps1
```

## Project layout

- `src/MainWindow.xaml` and `src/MainWindow.xaml.cs` contain the interface.
- `src/Core` contains file scanning, cleanup, and scheduling.
- `src/Assets` contains the app icon and its source.
- `dist/v17/release/ClearSpace.exe` is the current Windows x64 build.

## Uninstall apps

Select **Uninstaller** beside **Duplicates** to browse installed apps inside the main window. Select it again to return to your previous results. Search by name or publisher. Click a column to sort. Sizes are estimates and reported dates can reflect updates. Use **Windows Apps** for Store apps or unsupported uninstallers.

Use Ctrl or Shift to select multiple rows. Review the list before confirming. ClearSpace launches registered uninstallers one at a time and stops if an entry remains. Some uninstallers run silently or start another process. Refresh after they finish.

After removal, **Leftovers** opens with possible installation folders, caches, logs, settings, matching shortcuts and registry keys. Keep the window open while the installer finishes. If needed, click Refresh. Review each path before choosing Remove selected. Files and folders go to the Recycle Bin. Selected registry trees are exported to the Registry backups folder under %LOCALAPPDATA%\\ClearSpace before deletion. Shared data, services, drivers and unrecognized entries may remain.

**Force uninstall starts immediately.** Close the app first. For registered WinGet portable packages, ClearSpace uses the exact product code and can permanently purge the matching package folder, including files you added. MSI apps use Windows Installer. For other apps, ClearSpace can recycle an eligible dedicated installation folder and back up the registration under HKCU\Software\ClearSpace\UninstallBackups. Otherwise it starts the registered uninstaller, which may show its own prompts.

ClearSpace requests administrator access when opened. Cancelling closes the app. All interactive tools run under the approved administrator account. Scheduled cleanup runs separately with normal user permissions. Windows-protected items may remain.

## Removal checks

Run `dotnet run --project tests/Removal` on Windows. This creates temporary demo entries, a shortcut and test files under the current user. It sends demo items to the Recycle Bin and checks the registry export. After publishing the app locally, run `dotnet run --project tests/Interface` to check the window layouts, search, selection and icon loading.

## Safety notes

Review selected paths before confirming cleanup. Clearing caches can make an app rebuild data on its next run. Old file timestamps can be inaccurate. ClearSpace avoids deleting folders, reparse points, and system files.
