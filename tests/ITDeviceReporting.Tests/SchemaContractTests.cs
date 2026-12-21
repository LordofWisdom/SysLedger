using System.Text.Json;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Inventory;
using ITDeviceReporting.Localization;
using Xunit;

namespace ITDeviceReporting.Tests;

/// <summary>
/// SL-023: the published JSON schemas in docs/schema match what the app writes. A small built-in checker covers the
/// keywords the schemas use (type, required, properties, items, enum, const), so no test-only dependency is needed.
/// </summary>
public sealed class SchemaContractTests
{
    [Fact]
    public void ExampleReportMatchesReportSchema()
    {
        string root = FindRepoRoot();
        AssertValid(
            Path.Combine(root, "docs", "schema", "report.v1.json"),
            File.ReadAllText(Path.Combine(root, "examples", "CORP-LT-07_Advanced-Health-Audit_EN.json")));
    }

    [Fact]
    public void HandoverRecordMatchesHandoverSchema()
    {
        var loc = new JsonLocalizer("tr-TR");
        HandoverRecord record = HandoverRecordFactory.Create(HandoverTestKit.CreateReport(), new HandoverFormRequest
        {
            FormType = HandoverFormType.Temporary,
            TemporaryUntil = new DateOnly(2027, 1, 31),
            ManualItems = [new HandoverItem { ItemType = HandoverItemType.Mouse, ItemName = "Wireless mouse" }],
        }, loc);

        AssertValid(
            Path.Combine(FindRepoRoot(), "docs", "schema", "handover-record.v1.json"),
            JsonSerializer.Serialize(record, HandoverLedger.JsonOptions));
    }

    [Fact]
    public void InventoryExportMatchesInventorySchema()
    {
        AssertValid(
            Path.Combine(FindRepoRoot(), "docs", "schema", "inventory.v1.json"),
            InventoryExporter.BuildInventoryJson([HandoverTestKit.CreateReport()], DateTimeOffset.Now));
    }

    [Fact]
    public void CheckerRejectsMissingFieldAndWrongEnum()
    {
        string schema = Path.Combine(FindRepoRoot(), "docs", "schema", "inventory.v1.json");
        var errors = new List<string>();
        Check(Load(schema), JsonDocument.Parse("""{"Schema":"other","GeneratedAt":"x","Devices":[]}""").RootElement, "$", errors);

        Assert.Contains(errors, e => e.Contains("AppVersion", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("$.Schema", StringComparison.Ordinal));
    }

    private static void AssertValid(string schemaPath, string json)
    {
        var errors = new List<string>();
        using JsonDocument doc = JsonDocument.Parse(json);
        Check(Load(schemaPath), doc.RootElement, "$", errors);
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
    }

    private static JsonElement Load(string path) => JsonDocument.Parse(File.ReadAllText(path)).RootElement.Clone();

    private static void Check(JsonElement schema, JsonElement value, string path, List<string> errors)
    {
        if (schema.TryGetProperty("const", out JsonElement c) && c.ToString() != value.ToString())
        {
            errors.Add($"{path}: expected const {c}");
        }

        if (schema.TryGetProperty("enum", out JsonElement en) && !en.EnumerateArray().Any(e => e.ToString() == value.ToString()))
        {
            errors.Add($"{path}: '{value}' not in enum");
        }

        if (schema.TryGetProperty("type", out JsonElement type))
        {
            string[] allowed = type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(t => t.GetString()!).ToArray() : [type.GetString()!];
            if (!allowed.Any(t => Is(value, t)))
            {
                errors.Add($"{path}: expected {string.Join("|", allowed)}, got {value.ValueKind}");
                return;
            }
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            if (schema.TryGetProperty("required", out JsonElement req))
            {
                foreach (JsonElement r in req.EnumerateArray())
                {
                    if (!value.TryGetProperty(r.GetString()!, out _)) errors.Add($"{path}: missing required '{r.GetString()}'");
                }
            }

            if (schema.TryGetProperty("properties", out JsonElement props))
            {
                foreach (JsonProperty p in props.EnumerateObject())
                {
                    if (value.TryGetProperty(p.Name, out JsonElement child)) Check(p.Value, child, $"{path}.{p.Name}", errors);
                }
            }
        }

        if (value.ValueKind == JsonValueKind.Array && schema.TryGetProperty("items", out JsonElement items))
        {
            int i = 0;
            foreach (JsonElement child in value.EnumerateArray()) Check(items, child, $"{path}[{i++}]", errors);
        }
    }

    private static bool Is(JsonElement v, string type) => type switch
    {
        "object" => v.ValueKind == JsonValueKind.Object,
        "array" => v.ValueKind == JsonValueKind.Array,
        "string" => v.ValueKind == JsonValueKind.String,
        "boolean" => v.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "number" => v.ValueKind == JsonValueKind.Number,
        "integer" => v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out _),
        "null" => v.ValueKind == JsonValueKind.Null,
        _ => false,
    };

    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (Directory.Build.props) not found.");
    }
}
