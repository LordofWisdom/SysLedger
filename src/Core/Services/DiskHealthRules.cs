namespace ITDeviceReporting.Core.Services;

/// <summary>Values read from one disk; null means that Windows did not provide the value.</summary>
public sealed record DiskCounters(
    bool? FailurePredicted = null,
    int? TemperatureC = null,
    int? WearPercent = null,
    long? ReadErrors = null,
    long? WriteErrors = null,
    int? PowerOnHours = null,
    long? UncorrectedErrors = null)
{
    public bool AnyRead => FailurePredicted.HasValue || TemperatureC.HasValue || WearPercent.HasValue
        || ReadErrors.HasValue || WriteErrors.HasValue || PowerOnHours.HasValue || UncorrectedErrors.HasValue;

    /// <summary>Drops values that cannot be true; some drives answer with 0 °C or 255 % when they do not know.</summary>
    public DiskCounters WithoutImpossibleValues() => this with
    {
        TemperatureC = TemperatureC is > 0 and < 120 ? TemperatureC : null,
        WearPercent = WearPercent is >= 0 and <= 100 ? WearPercent : null,
        ReadErrors = ReadErrors is >= 0 ? ReadErrors : null,
        WriteErrors = WriteErrors is >= 0 ? WriteErrors : null,
        PowerOnHours = PowerOnHours is >= 0 ? PowerOnHours : null,
        UncorrectedErrors = UncorrectedErrors is >= 0 ? UncorrectedErrors : null
    };
}

/// <summary>Translates disk states of Windows into the four states of a report: Healthy, Warning, Unhealthy, Unknown.</summary>
public static class DiskHealthRules
{
    public const string Healthy = "Healthy";
    public const string Warning = "Warning";
    public const string Unhealthy = "Unhealthy";
    public const string Unknown = "Unknown";

    /// <summary>
    /// Asks for wear, temperature and errors of one drive. Windows answers a plain SELECT on the counters with "nothing
    /// there", also for administrators; they are only reached from the drive.
    /// </summary>
    public static string CounterQuery(string objectId)
    {
        ArgumentNullException.ThrowIfNull(objectId);
        string name = objectId.Replace(@"\", @"\\").Replace("\"", "\\\"");
        return $"ASSOCIATORS OF {{MSFT_PhysicalDisk.ObjectId=\"{name}\"}} WHERE ResultClass = MSFT_StorageReliabilityCounter";
    }

    /// <summary>MSFT_PhysicalDisk.HealthStatus.</summary>
    public static string FromStorageCode(int? code) => code switch
    {
        0 => Healthy,
        1 => Warning,
        2 => Unhealthy,
        _ => Unknown
    };

    /// <summary>MSFT_PhysicalDisk.OperationalStatus. Empty when Windows gave no value or one without a known meaning.</summary>
    public static string OperationalText(IEnumerable<int> codes)
    {
        ArgumentNullException.ThrowIfNull(codes);
        return string.Join(", ", codes.Select(code => code switch
        {
            2 => "OK",
            3 => "Degraded",
            4 => "Stressed",
            5 => "Predictive Failure",
            6 => "Error",
            7 => "Non-Recoverable Error",
            8 => "Starting",
            9 => "Stopping",
            10 => "Stopped",
            11 => "In Service",
            12 => "No Contact",
            13 => "Lost Communication",
            _ => string.Empty
        }).Where(text => text.Length > 0).Distinct());
    }

    /// <summary>Win32_DiskDrive.Status, used when the storage classes are not available. "Pred Fail" is a SMART failure prediction.</summary>
    public static string FromWin32Status(string? status) => status?.Trim().ToUpperInvariant() switch
    {
        "OK" => Healthy,
        "DEGRADED" or "STRESSED" => Warning,
        "PRED FAIL" or "ERROR" or "NONRECOVER" => Unhealthy,
        _ => Unknown
    };

    /// <summary>
    /// Text key of the SMART column. "Normal" needs a value that says something about the condition; a temperature or the
    /// operating hours alone do not. Errors count only when the drive could not repair them: the total of Windows contains
    /// repaired ones, which healthy drives have as well.
    /// </summary>
    public static string SmartTextKey(DiskCounters counters, string healthStatus, bool isAdministrator)
    {
        ArgumentNullException.ThrowIfNull(counters);
        if (counters.FailurePredicted == true) return "common.smartFailed";
        if (!counters.AnyRead) return isAdministrator ? "common.smartUnavailable" : "common.smartAdminRequired";

        bool stressed = healthStatus is Unhealthy or Warning
            || counters.TemperatureC is >= 70 || counters.WearPercent is >= 90 || counters.UncorrectedErrors is > 0;
        if (stressed) return "common.warning";

        bool conditionRead = counters.FailurePredicted.HasValue || counters.WearPercent.HasValue
            || counters.ReadErrors.HasValue || counters.WriteErrors.HasValue || healthStatus == Healthy;
        return conditionRead ? "common.smartHealthy" : "common.smartUnavailable";
    }

    /// <summary>
    /// True when a SMART row belongs to the disk. Windows names the row like the device plus "_" and a number, so
    /// "...&amp;1" must not match the row of "...&amp;10".
    /// </summary>
    public static bool IsSmartRowOf(string? pnpDeviceId, string? instanceName)
    {
        if (string.IsNullOrWhiteSpace(pnpDeviceId) || string.IsNullOrWhiteSpace(instanceName)) return false;
        if (!instanceName.StartsWith(pnpDeviceId, StringComparison.OrdinalIgnoreCase)) return false;
        string rest = instanceName[pnpDeviceId.Length..];
        return rest.Length == 0 || (rest.Length > 1 && rest[0] == '_' && rest[1..].All(char.IsAsciiDigit));
    }
}
