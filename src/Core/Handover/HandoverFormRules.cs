using ITDeviceReporting.Core.Models;

namespace ITDeviceReporting.Core.Handover;

/// <summary>
/// UI-independent rules for the handover form screen, so they can be unit tested without WPF:
/// which fields a form type needs, what blocks generation, and which earlier handovers a return can refer to.
/// Error and reason values are localization keys.
/// </summary>
public static class HandoverFormRules
{
    public const string MaskedReportKey = "handover.ui.reason.masked";
    public const string MissingJsonKey = "handover.ui.reason.noJson";
    public const string RecipientRequiredKey = "handover.ui.error.recipient";
    public const string TemporaryUntilRequiredKey = "handover.ui.error.temporaryUntil";
    public const string TemporaryUntilBeforeDateKey = "handover.ui.error.temporaryUntilBefore";
    public const string ReturnReasonRequiredKey = "handover.ui.error.returnReason";
    public const string NoItemsKey = "handover.ui.error.noItems";
    public const string TemplateRequiredKey = "handover.ui.error.template";

    public static bool NeedsTemporaryUntil(HandoverFormType type) => type == HandoverFormType.Temporary;

    public static bool IsReturn(HandoverFormType type) =>
        type is HandoverFormType.Return or HandoverFormType.TemporaryReturn;

    /// <summary>Returns null when a form may be created from the report, otherwise the localization key of the reason.</summary>
    public static string? BlockReason(FullDeviceReport? report, bool hasJson)
    {
        if (!hasJson || report is null) return MissingJsonKey;
        return report.IsMasked ? MaskedReportKey : null;
    }

    /// <summary>Pre-fills a request from the report's handover data, then from remembered technician values.</summary>
    public static HandoverFormRequest CreateDefaults(
        FullDeviceReport report,
        string? rememberedTechnicianName = null,
        string? rememberedTechnicianTitle = null,
        string? rememberedOrganization = null,
        string? rememberedDeliveryLocation = null,
        DateOnly? today = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        CorporateHandoverMetadata h = report.Handover ?? new CorporateHandoverMetadata();
        return new HandoverFormRequest
        {
            FormDate = today ?? DateOnly.FromDateTime(DateTime.Today),
            RecipientName = h.AssignedTo.Trim(),
            RecipientTitle = h.RecipientTitle.Trim(),
            Department = h.Department.Trim(),
            Organization = First(h.OrganizationName, rememberedOrganization),
            DeliveryLocation = First(h.DeliveryLocation, rememberedDeliveryLocation),
            TechnicianName = First(h.TechnicianName, rememberedTechnicianName),
            TechnicianTitle = First(h.TechnicianTitle, rememberedTechnicianTitle),
        };
    }

    /// <summary>Checks the request before generation. Returns localization keys; empty means valid.</summary>
    public static List<string> Validate(HandoverFormRequest request, bool hasTemplate, int detectedItemCount)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new List<string>();
        if (!hasTemplate) errors.Add(TemplateRequiredKey);
        if (string.IsNullOrWhiteSpace(request.RecipientName)) errors.Add(RecipientRequiredKey);

        if (NeedsTemporaryUntil(request.FormType))
        {
            if (request.TemporaryUntil is null) errors.Add(TemporaryUntilRequiredKey);
            else if (request.TemporaryUntil < request.FormDate) errors.Add(TemporaryUntilBeforeDateKey);
        }

        if (IsReturn(request.FormType) && request.ReturnReason == HandoverReturnReason.None)
        {
            errors.Add(ReturnReasonRequiredKey);
        }

        int detected = request.IncludeDetectedItems
            ? Enumerable.Range(0, detectedItemCount).Count(i => !request.ExcludedDetectedItems.Contains(i))
            : 0;
        int manual = request.ManualItems.Count(m => !string.IsNullOrWhiteSpace(m.ItemName));
        if (detected + manual == 0) errors.Add(NoItemsKey);

        return errors;
    }

    /// <summary>
    /// Earlier handovers of the same device that a return can refer to: handed-out forms that no later return
    /// already points at. Newest first. A temporary return only lists temporary handovers.
    /// </summary>
    public static List<HandoverRecord> ReturnCandidates(IEnumerable<HandoverRecord> records, string formNo, HandoverFormType returnType)
    {
        ArgumentNullException.ThrowIfNull(records);
        List<HandoverRecord> all = records.ToList();
        var returned = all
            .Where(r => IsReturn(r.FormType) && r.RelatedRecordId is not null)
            .Select(r => r.RelatedRecordId!.Value)
            .ToHashSet();

        return all
            .Where(r => string.Equals(r.FormNo, formNo, StringComparison.OrdinalIgnoreCase))
            .Where(r => returnType == HandoverFormType.TemporaryReturn
                ? r.FormType == HandoverFormType.Temporary
                : r.FormType is HandoverFormType.Assign or HandoverFormType.Additional or HandoverFormType.Temporary)
            .Where(r => !returned.Contains(r.RecordId))
            .OrderByDescending(r => r.CreatedAt)
            .ToList();
    }

    private static string First(string? primary, string? fallback) =>
        !string.IsNullOrWhiteSpace(primary) ? primary.Trim() : (fallback ?? string.Empty).Trim();
}
