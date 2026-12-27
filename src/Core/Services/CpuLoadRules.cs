namespace ITDeviceReporting.Core.Services;

/// <summary>Windows sometimes leaves the processor load empty while the computer is busy. The health score then loses a value it had a minute before.</summary>
public static class CpuLoadRules
{
    /// <summary>Average load of all processors, read once more when the first answer has no value. Null when both are empty.</summary>
    public static int? Read(IEnumerable<int?> first, Func<IEnumerable<int?>> readAgain)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(readAgain);
        return Average(first) ?? Average(readAgain());
    }

    private static int? Average(IEnumerable<int?> loads) =>
        loads.Where(load => load is >= 0 and <= 100).Average() is { } average ? (int)Math.Round(average) : null;
}
