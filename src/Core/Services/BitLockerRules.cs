using ITDeviceReporting.Core.Models;

namespace ITDeviceReporting.Core.Services;

/// <summary>What the report says about BitLocker. <paramref name="Protected"/> is true only while the key protects the data.</summary>
public readonly record struct BitLockerReading(bool Protected, string TextKey, DataReliability Reliability);

/// <summary>
/// Translates the codes of Windows into a statement for the report. Returns null when Windows gave no usable answer,
/// so that "not read" never becomes "not encrypted".
/// </summary>
public static class BitLockerRules
{
    /// <summary>
    /// Win32_EncryptableVolume (administrator). ProtectionStatus: 0 off, 1 on, 2 cannot be determined.
    /// ConversionStatus: 0 decrypted, 1 encrypted, 2 encrypting, 3 decrypting, 4 encryption paused, 5 decryption paused.
    /// </summary>
    public static BitLockerReading? FromWmi(int? protectionStatus, int? conversionStatus) => (protectionStatus, conversionStatus) switch
    {
        (1, _) => new(true, "common.bitlockerOn", DataReliability.Verified),
        (0, 0) => new(false, "common.bitlockerOff", DataReliability.Verified),
        (0, 2) => new(false, "common.bitlockerEncrypting", DataReliability.Verified),
        (0, 3) => new(false, "common.bitlockerDecrypting", DataReliability.Verified),
        (0, 1 or 4 or 5) => new(false, "common.bitlockerSuspended", DataReliability.Verified),
        _ => null
    };

    /// <summary>System.Volume.BitLockerProtection of Windows Explorer (no administrator rights needed).</summary>
    public static BitLockerReading? FromShell(int? value) => value switch
    {
        1 => new(true, "common.bitlockerOn", DataReliability.Supported),
        2 => new(false, "common.bitlockerOff", DataReliability.Supported),
        3 => new(false, "common.bitlockerEncrypting", DataReliability.Supported),
        4 => new(false, "common.bitlockerDecrypting", DataReliability.Supported),
        5 => new(false, "common.bitlockerSuspended", DataReliability.Supported),
        6 => new(true, "common.bitlockerLocked", DataReliability.Supported),
        8 => new(false, "common.bitlockerWaiting", DataReliability.Supported),
        _ => null
    };
}
