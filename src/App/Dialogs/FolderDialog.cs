using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Cs2Benchmark.App.Dialogs;

/// <summary>The folder dialog of Windows. .NET Framework itself only has the one from Windows 2000.</summary>
static class FolderDialog
{
    /// <summary>Returns the folder, or null when the user chose none.</summary>
    public static string? Ask(Window owner, string title, string start)
    {
        var dialog = (IFileOpenDialog)new FileOpenDialog();
        try
        {
            dialog.GetOptions(out uint options); dialog.SetOptions(options | PickFolders | OnlyFiles | PathMustExist); dialog.SetTitle(title);
            Guid item = typeof(IShellItem).GUID; if (SHCreateItemFromParsingName(start, IntPtr.Zero, ref item, out IShellItem? folder) == 0 && folder != null) dialog.SetFolder(folder); // a folder that does not exist yet cannot be shown
            int result = dialog.Show(new WindowInteropHelper(owner).Handle); if (result == Cancelled) return null; Marshal.ThrowExceptionForHR(result);
            dialog.GetResult(out IShellItem chosen); chosen.GetDisplayName(FileSystemPath, out string path); return path;
        }
        finally { Marshal.FinalReleaseComObject(dialog); }
    }

    const uint PickFolders = 0x20, OnlyFiles = 0x40, PathMustExist = 0x800, FileSystemPath = 0x80058000; const int Cancelled = unchecked((int)0x800704C7);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid id, out IShellItem? item);

    [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialog { }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid id, out IntPtr result); void GetParent(out IShellItem parent);
        void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name); void GetAttributes(uint mask, out uint attributes); void Compare(IShellItem other, uint hint, out int order);
    }

    // The order of the methods is the interface, so the ones that are not used have to be here too.
    [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOpenDialog
    {
        [PreserveSig] int Show(IntPtr owner); void SetFileTypes(uint count, IntPtr types); void SetFileTypeIndex(uint index); void GetFileTypeIndex(out uint index); void Advise(IntPtr events, out uint cookie); void Unadvise(uint cookie);
        void SetOptions(uint options); void GetOptions(out uint options); void SetDefaultFolder(IShellItem folder); void SetFolder(IShellItem folder); void GetFolder(out IShellItem folder); void GetCurrentSelection(out IShellItem item);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name); void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name); void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title); void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string text); void GetResult(out IShellItem item);
    }
}
