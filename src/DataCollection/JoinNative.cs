using System.Runtime.InteropServices;

namespace ITDeviceReporting.DataCollection;

/// <summary>
/// Asks this computer whether it belongs to a domain. The answer is stored locally, so no domain controller is needed.
/// Used when a policy closes WMI, which normally gives the answer.
/// </summary>
internal static class JoinNative
{
    private const int Workgroup = 2;
    private const int Domain = 3;

    /// <summary>Null when Windows did not say it. The name of a domain is its short name.</summary>
    public static (bool? DomainJoined, string Name) Read()
    {
        IntPtr buffer = IntPtr.Zero;
        try
        {
            if (NetGetJoinInformation(null, out buffer, out int status) != 0) return (null, string.Empty);
            string name = Marshal.PtrToStringUni(buffer)?.Trim() ?? string.Empty;
            return status switch
            {
                Domain => (true, name),
                Workgroup => (false, name),
                _ => (null, string.Empty),
            };
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return (null, string.Empty);
        }
        finally
        {
            if (buffer != IntPtr.Zero) _ = NetApiBufferFree(buffer);
        }
    }

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int NetGetJoinInformation(string? server, out IntPtr name, out int status);

    [DllImport("netapi32.dll")]
    private static extern int NetApiBufferFree(IntPtr buffer);
}
