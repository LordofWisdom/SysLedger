using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;

namespace ITDeviceReporting.Core.Interfaces;

public interface ICoreInventoryCollector
{
    Task<CoreInventoryData> CollectAsync(
        ReportOptions options,
        ILocalizer localizer,
        IList<CollectionWarning> warnings,
        CancellationToken cancellationToken);
}

public interface IPeripheralCollector
{
    Task<PeripheralInventoryData> CollectAsync(
        ReportOptions options,
        ILocalizer localizer,
        IList<CollectionWarning> warnings,
        CancellationToken cancellationToken);
}

public interface IHealthTelemetryCollector
{
    Task<HealthTelemetryData> CollectAsync(
        CoreInventoryData core,
        ReportOptions options,
        ILocalizer localizer,
        IList<CollectionWarning> warnings,
        CancellationToken cancellationToken);
}

public interface IReportGenerator
{
    string Extension { get; }
    string Generate(FullDeviceReport report, ILocalizer localizer, string outputFilePath);
}
