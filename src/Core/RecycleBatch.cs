using System.IO;
using System.Runtime.InteropServices;

namespace ClearSpace;

// Queue absolute paths on the Windows shell's STA thread. No direct-delete fallback.
static class RecycleBatch
{
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem {}

    [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation
    {
        void Advise();
        void Unadvise();
        void SetOperationFlags(uint flags);
        void SetProgressMessage();
        void SetProgressDialog();
        void SetProperties();
        void SetOwnerWindow();
        void ApplyPropertiesToItem();
        void ApplyPropertiesToItems();
        void RenameItem();
        void RenameItems();
        void MoveItem();
        void MoveItems();
        void CopyItem();
        void CopyItems();
        void DeleteItem(IShellItem item, IntPtr sink);
        void DeleteItems();
        void NewItem();
        void PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, PreserveSig=false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid,
        out IShellItem item);

    public static bool Move(List<Item> files)
    {
        if(files.Count==0) return true;
        var clsid=new Guid("3AD05575-8857-4850-9277-11B85BDB8E09");
        var iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
        var op=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(clsid)!)!;
        var queued=new List<Item>();
        try
        {
            const uint recycle=0x80000, silent=4, warnPermanent=0x4000, noConfirm=16, undo=64;
            op.SetOperationFlags(recycle | silent | warnPermanent | noConfirm | undo);
            foreach(var file in files)
            {
                try
                {
                    SHCreateItemFromParsingName(file.Path,IntPtr.Zero,ref iid,out IShellItem shellItem);
                    try { op.DeleteItem(shellItem,IntPtr.Zero); queued.Add(file); }
                    finally { Marshal.ReleaseComObject(shellItem); }
                }
                catch(COMException) {}
                catch(IOException) {}
            }
            if(queued.Count==0) return true;
            op.PerformOperations();
            op.GetAnyOperationsAborted(out bool aborted);
            return !aborted;
        }
        finally
        {
            Marshal.ReleaseComObject(op);
            foreach(var file in queued)
            {
                try { File.GetAttributes(file.Path); }
                catch(FileNotFoundException) { file.Removed=true; }
                catch(IOException) {}
                catch(UnauthorizedAccessException) {}
            }
        }
    }
}
