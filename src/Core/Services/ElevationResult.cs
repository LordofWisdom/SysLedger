using System.ComponentModel;

namespace ITDeviceReporting.Core.Services;

/// <summary>What happened when the program asked Windows to start it again as administrator.</summary>
public enum ElevationResult
{
    Started,
    Declined,
    Failed
}

public static class ElevationResults
{
    private const int ErrorCancelled = 1223;

    /// <summary>Windows reports "No" in its administrator question as error 1223; everything else is a real failure.</summary>
    public static ElevationResult FromError(Exception error) =>
        error is Win32Exception { NativeErrorCode: ErrorCancelled } ? ElevationResult.Declined : ElevationResult.Failed;
}
