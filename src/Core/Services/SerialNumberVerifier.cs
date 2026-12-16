using ITDeviceReporting.Core.Models;

namespace ITDeviceReporting.Core.Services;

/// <summary>
/// Multi-source hardware serial number verifier.
/// Evaluates readings from BIOS/SMBIOS (Win32_BIOS), ComputerSystemProduct (IdentifyingNumber),
/// SystemEnclosure (Chassis), BaseBoard (Motherboard), and optional OEM registry sources.
/// Never invents synthetic or random serial numbers; always reports explicit verification state.
/// </summary>
public static class SerialNumberVerifier
{
    public static SerialVerificationResult Verify(IEnumerable<SerialSourceReading> rawReadings)
    {
        var readings = new List<SerialSourceReading>();
        foreach (SerialSourceReading item in rawReadings)
        {
            string raw = (item.RawValue ?? string.Empty).Trim();
            bool isEmpty = string.IsNullOrWhiteSpace(raw);
            bool isPlaceholder = !isEmpty && HardwareValueValidator.IsOemPlaceholder(raw);
            string cleaned = (!isEmpty && !isPlaceholder) ? HardwareValueValidator.CleanOrEmpty(raw) : string.Empty;

            readings.Add(new SerialSourceReading
            {
                Source = item.Source,
                RawValue = raw,
                CleanedValue = cleaned,
                IsPlaceholder = isPlaceholder,
                QuerySucceeded = item.QuerySucceeded,
                IsPrimarySystemSource = item.IsPrimarySystemSource,
                Error = item.Error ?? string.Empty
            });
        }

        var result = new SerialVerificationResult { Sources = readings };

        if (readings.Count == 0 || readings.All(r => !r.QuerySucceeded))
        {
            result.Status = SerialVerificationStatus.Unavailable;
            return result;
        }

        // Primary system serial sources (Win32_BIOS, Win32_ComputerSystemProduct, Win32_SystemEnclosure)
        List<SerialSourceReading> primaryValid = readings
            .Where(r => r.IsPrimarySystemSource && r.QuerySucceeded && !string.IsNullOrWhiteSpace(r.CleanedValue))
            .ToList();

        // Secondary hardware sources (e.g. Win32_BaseBoard — often distinct from system chassis serial on OEM laptops)
        List<SerialSourceReading> secondaryValid = readings
            .Where(r => !r.IsPrimarySystemSource && r.QuerySucceeded && !string.IsNullOrWhiteSpace(r.CleanedValue))
            .ToList();

        if (primaryValid.Count > 0)
        {
            List<string> distinctPrimary = primaryValid
                .Select(r => NormalizeForComparison(r.CleanedValue))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (distinctPrimary.Count == 1)
            {
                SerialSourceReading chosen = primaryValid[0];
                result.ResolvedSerial = chosen.CleanedValue;
                result.PrimarySource = string.Join(" + ", primaryValid.Select(r => r.Source));
                // 2+ independent primary sources agree => Verified; single primary source => Detected
                result.Status = primaryValid.Count >= 2
                    ? SerialVerificationStatus.Verified
                    : SerialVerificationStatus.Detected;

                // Note BaseBoard discrepancy purely as informational context if needed, NOT as a system serial conflict
                // (OEM laptops like Lenovo/Dell/HP routinely burn a separate motherboard serial vs system/BIOS serial)
                return result;
            }

            // Multiple primary system sources returned DIFFERENT non-placeholder serials!
            // Prefer Win32_BIOS or Win32_ComputerSystemProduct in priority order, and flag explicitly as Conflicting.
            SerialSourceReading preferred = primaryValid[0];
            result.ResolvedSerial = preferred.CleanedValue;
            result.PrimarySource = preferred.Source;
            result.Status = SerialVerificationStatus.Conflicting;
            result.ConflictSummary = string.Join(" vs ", primaryValid.Select(r => $"{r.Source}={r.CleanedValue}"));
            return result;
        }

        // No primary system serial found — check secondary sources (e.g. BaseBoard) as fallback with Detected status
        if (secondaryValid.Count > 0)
        {
            SerialSourceReading fallback = secondaryValid[0];
            result.ResolvedSerial = fallback.CleanedValue;
            result.PrimarySource = $"{fallback.Source} (Fallback)";
            result.Status = SerialVerificationStatus.Detected;
            return result;
        }

        // No valid serial from any source: distinguish OEM Placeholder vs Missing vs Unavailable
        bool anyPlaceholder = readings.Any(r => r.QuerySucceeded && r.IsPlaceholder);
        result.Status = anyPlaceholder
            ? SerialVerificationStatus.InvalidPlaceholder
            : SerialVerificationStatus.Missing;
        return result;
    }

    public static DataReliability MapToDataReliability(SerialVerificationStatus status) => status switch
    {
        SerialVerificationStatus.Verified => DataReliability.Verified,
        SerialVerificationStatus.Detected => DataReliability.Supported,
        SerialVerificationStatus.Conflicting => DataReliability.Conflicting,
        SerialVerificationStatus.InvalidPlaceholder => DataReliability.Unverified,
        SerialVerificationStatus.Missing => DataReliability.Unverified,
        _ => DataReliability.Unavailable
    };

    private static string NormalizeForComparison(string value) =>
        value.Trim().Replace(" ", string.Empty, StringComparison.Ordinal);
}
