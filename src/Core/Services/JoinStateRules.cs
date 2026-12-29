using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.Core.Services;

/// <summary>What Windows says about the membership of the computer; null means that the value could not be read.</summary>
public sealed record JoinReading(bool? DomainJoined, bool? EntraJoined, bool? WorkplaceJoined, string DomainName = "", string TenantName = "");

/// <summary>Text and reliability of the join state. "Workgroup" is only stated when Windows denied every other membership.</summary>
public static class JoinStateRules
{
    public static (string Text, DataReliability Reliability) Describe(JoinReading reading, ILocalizer loc)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(loc);

        string domain = reading.DomainName.Trim();
        DataReliability reliability = reading.DomainJoined.HasValue && reading.EntraJoined.HasValue
            ? DataReliability.Verified
            : DataReliability.Unverified;

        if (reading.DomainJoined == true)
        {
            // No name in brackets when it is unknown: masking would take the word there for the name of the company
            string name = domain.Length == 0 ? string.Empty : reading.EntraJoined == true ? $" ({domain} + Entra ID)" : $" ({domain})";
            return ((reading.EntraJoined == true ? "Hybrid Joined" : "Domain") + name, reliability);
        }

        if (reading.EntraJoined == true) return ("Microsoft Entra ID", reliability);
        if (reliability != DataReliability.Verified) return (loc.Get("common.unverified"), reliability);

        string workgroup = domain.Length == 0 ? loc.Get("common.workgroup") : $"{loc.Get("common.workgroup")} ({domain})";
        if (reading.WorkplaceJoined != true)
        {
            return (workgroup, reading.WorkplaceJoined.HasValue ? DataReliability.Verified : DataReliability.Unverified);
        }

        string registered = loc.Get("common.workplaceJoined");
        return ($"{workgroup} | {(string.IsNullOrWhiteSpace(reading.TenantName) ? registered : $"{registered}: {reading.TenantName}")}", reliability);
    }
}
