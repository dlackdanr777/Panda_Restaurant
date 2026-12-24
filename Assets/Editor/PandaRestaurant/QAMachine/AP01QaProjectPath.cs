#if UNITY_EDITOR
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Expands Windows 8.3 aliases before comparing existing project directories.
// Expansion failure is an error, never permission to fall back to input text.
internal static class AP01QaProjectPath
{
    [DllImport("kernel32.dll", EntryPoint = "GetLongPathNameW", CharSet = CharSet.Unicode,
        ExactSpelling = true, SetLastError = true)]
    private static extern uint GetLongPathName(string path, StringBuilder output, uint capacity);

    internal static string ExpandExistingPath(string path)
    {
        string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (full.Length == 0 || !Directory.Exists(full))
            throw new DirectoryNotFoundException("The QA project directory must already exist.");
        var output = new StringBuilder(512);
        uint length = GetLongPathName(full, output, (uint)output.Capacity);
        if (length == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not expand the project path.");
        if (length >= output.Capacity)
        {
            output = new StringBuilder(checked((int)length + 1));
            length = GetLongPathName(full, output, (uint)output.Capacity);
            if (length == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not expand the project path.");
            if (length >= output.Capacity) throw new IOException("The project path changed while being resolved.");
        }
        return Path.GetFullPath(output.ToString()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    internal static bool Matches(string candidate, string expected)
        => string.Equals(ExpandExistingPath(candidate), ExpandExistingPath(expected), StringComparison.OrdinalIgnoreCase);
}
#endif
