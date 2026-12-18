using Microsoft.Win32.SafeHandles;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ClearSpace;

static class FileRemoval
{
    const uint DeleteAccess = 0x10000, ReadAttributes = 0x80, OpenExisting = 3, OpenReparsePoint = 0x00200000;
    const int FileDispositionInfo = 4;

    [StructLayout(LayoutKind.Sequential)]
    struct Metadata
    {
        public FileAttributes Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
    static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
        uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Metadata metadata);
    [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
    static extern uint GetFinalPathNameByHandle(SafeFileHandle handle, StringBuilder path, uint length, uint flags);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle handle, int kind, ref int data, uint length);

    static string Failure()
    {
        int code=Marshal.GetLastWin32Error();
        return code switch
        {
            2 or 3 => "No longer found",
            5 => "Access denied",
            32 or 33 or 1224 => "In use",
            _ => $"Windows error {code}"
        };
    }

    // Keep one handle from validation through deletion. Readers must allow deletion.
    public static string? CheckAccess(Item item)
    {
        string target=item.Path.StartsWith(@"\\?\",StringComparison.Ordinal) ? item.Path : @"\\?\"+item.Path;
        using var handle=CreateFile(target,DeleteAccess | ReadAttributes,(uint)FileShare.Read,
            IntPtr.Zero,OpenExisting,OpenReparsePoint,IntPtr.Zero);
        if(handle.IsInvalid) return Failure();
        return null;
    }

    public static string? Delete(Item item)
    {
        try
        {
            var file=new FileInfo(item.Path);
            if(!file.Exists) return "No longer found";
            if(file.IsReadOnly) return "Read-only";
            if((file.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint |
                FileAttributes.System | FileAttributes.Offline | FileAttributes.Encrypted))!=0)
                return "Protected file";
            if(file.Length!=item.Bytes || file.LastWriteTimeUtc!=item.Stamp ||
                file.CreationTimeUtc!=item.Created) return "File changed";
            File.Delete(item.Path);
            return file.Exists || File.Exists(item.Path) ? "Could not remove" : null;
        }
        catch(UnauthorizedAccessException) { return "Access denied"; }
        catch(IOException error)
        {
            int code=error.HResult & 0xffff;
            return code switch
            {
                2 or 3 => "No longer found",
                5 => "Access denied",
                32 or 33 => "In use",
                _ => "Windows file error " + code
            };
        }
    }
}
