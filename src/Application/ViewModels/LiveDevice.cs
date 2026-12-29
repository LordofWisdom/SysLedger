using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.App.ViewModels;

/// <summary>The few figures Windows answers at once, without a report: name, running time, memory and system drive.</summary>
public sealed record LiveDevice(string Name, TimeSpan Uptime, double MemoryUsedPercent, double MemoryTotalGb, double DriveUsedPercent, double DriveFreeGb, double DriveTotalGb)
{
    public static LiveDevice Read()
    {
#if DEBUG
        // Screenshots of the real window must not show the computer they are taken on
        if (Environment.GetEnvironmentVariable("SYSLEDGER_DEV_DEVICE") is { Length: > 0 } name) return new LiveDevice(name, new TimeSpan(2, 5, 12, 0), 46, 32, 57, 410, 953);
#endif
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        bool hasMemory = GlobalMemoryStatusEx(ref memory);
        double total = 0, free = 0;
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            total = drive.TotalSize / 1073741824.0;
            free = drive.TotalFreeSpace / 1073741824.0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Zero is shown as "not read"
        }

        return new LiveDevice(
            Environment.MachineName,
            TimeSpan.FromMilliseconds(Environment.TickCount64),
            hasMemory ? memory.Load : 0,
            hasMemory ? memory.TotalPhysical / 1073741824.0 : 0,
            total > 0 ? (total - free) / total * 100 : 0,
            free,
            total);
    }

    public string UptimeText(ILocalizer loc) => Uptime.TotalDays >= 1
        ? loc.Format("main.live.days", (int)Uptime.TotalDays, Uptime.Hours)
        : loc.Format("main.live.hours", (int)Uptime.TotalHours, Uptime.Minutes);

    public string MemoryText(ILocalizer loc) => MemoryTotalGb <= 0
        ? loc.Get("common.unverified")
        : loc.Format("main.live.memory", Number(MemoryUsedPercent, loc), Number(MemoryTotalGb, loc));

    public string DriveText(ILocalizer loc) => DriveTotalGb <= 0
        ? loc.Get("common.unverified")
        : loc.Format("main.live.drive", Number(DriveFreeGb, loc), Number(DriveTotalGb, loc));

    private static string Number(double value, ILocalizer loc) => value.ToString("N0", CultureInfo.GetCultureInfo(loc.LanguageCode));

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
#pragma warning disable SYSLIB1054
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
#pragma warning restore SYSLIB1054

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint Load;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }
}
