using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TrayHider.Interop;

internal static class ExecutableFileIdentity
{
    internal static bool Matches(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
        if (string.Equals(left, right, StringComparison.OrdinalIgnoreCase)) return true;
        // Different DOS paths can refer to the same file (mount point, junction, hard link).
        // Do not fall back to the filename or file contents.
        return Read(left) is { } first && Read(right) is { } second && first.Equals(second);
    }

    private static FileIdentity? Read(string path)
    {
        if (!Path.IsPathFullyQualified(path)) return null;
        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            return GetFileInformationByHandleEx(handle, 18 /* FileIdInfo */, out var id,
                (uint)Marshal.SizeOf<FileIdentity>()) && (id.Low != 0 || id.High != 0) ? id : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileIdentity
    {
        public ulong Volume;
        public ulong Low;
        public ulong High;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass,
        out FileIdentity information, uint bufferSize);
}
