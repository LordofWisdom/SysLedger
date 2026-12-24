using System.Runtime.InteropServices;

// The portable EXE is often started, even as administrator, from a downloads folder. A file named like a Windows
// library next to it must never be loaded instead of the real one.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
