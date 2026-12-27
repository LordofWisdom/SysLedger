namespace ITDeviceReporting.Core.Services;

/// <summary>
/// An on / off option that a start argument can set for one session. The saved setting stays as it is
/// until the person at the computer changes the option.
/// </summary>
public sealed class SessionOption(bool? startValue = null)
{
    private bool? _startValue = startValue;

    /// <summary>The value that counts now: the start argument first, then the saved setting.</summary>
    public bool Current(bool saved) => _startValue ?? saved;

    /// <summary>Returns the value to save after a person confirmed or changed the option.</summary>
    public bool Choose(bool saved, bool chosen)
    {
        if (chosen == Current(saved)) return saved;
        _startValue = null;
        return chosen;
    }
}
