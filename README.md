# ClearSpace

ClearSpace is a Windows desktop tool for reviewing temporary files and app caches, finding duplicate files, and cleaning selected items.

## Download and run

Download [ClearSpace.exe](dist/v14/ClearSpace.exe). The app requires the .NET 8 Desktop Runtime for Windows x64.

1. Open ClearSpace.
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
dotnet publish src/ClearSpace.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:EnableSingleFileAnalyzer=false -p:Version=14.0.0 -o dist/v14 --source .
```

The icon source is in `src/Assets/Mark.xaml`. Rebuild its ICO with:

```powershell
powershell.exe -NoProfile -STA -File src/Assets/BuildIcon.ps1
```

## Project layout

- `src/MainWindow.xaml` and `src/MainWindow.xaml.cs` contain the interface.
- `src/Core` contains file scanning, cleanup, and scheduling.
- `src/Assets` contains the app icon and its source.
- `dist/v14/ClearSpace.exe` is the current Windows x64 build.

## Uninstall apps

Open **Tools > Uninstall apps** to search registered desktop apps by name or publisher. Click a column to sort. Sizes are estimates and reported dates can reflect updates. Use **Windows Apps** for Store apps or unsupported uninstallers.

Use Ctrl or Shift to select multiple rows. Review the list before confirming. ClearSpace launches registered uninstallers one at a time and stops if an entry remains. Some uninstallers run silently or start another process. Refresh after they finish.

After removal, ClearSpace offers matching installation folders and named caches or logs under exact app names in Local and Roaming AppData. Review each path before sending it to the Recycle Bin. If an installer finishes later, refresh in the same window.

**Force uninstall** bypasses a broken uninstaller. Close the app first. This option requires one non-MSI app with a matching dedicated folder directly under Program Files, Program Files (x86), or LocalAppData\\Programs. It checks other listed apps for shared paths, backs up the uninstall values under HKCU\\Software\\ClearSpace\\UninstallBackups, recycles the entire folder including any saved data inside, then removes the registration. Protected folders may require additional permissions. Services, shortcuts and other settings may remain. Restoring the folder alone does not restore the registration.

## Removal checks

Run `dotnet run --project tests/Removal` on Windows. This creates a temporary demo entry under the current user and sends demo folders to the Recycle Bin.

## Safety notes

Review selected paths before confirming cleanup. Clearing caches can make an app rebuild data on its next run. Old file timestamps can be inaccurate. ClearSpace avoids deleting folders, reparse points, and system files.
