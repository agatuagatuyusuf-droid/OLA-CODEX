using System.Text.Json;

namespace AutoTinyClone.Core;

public static class PackageJsonSerializer
{
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static AutoflowPackage Deserialize(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.TryGetProperty("schemaVersion", out var schemaVersionElement)
            && schemaVersionElement.ValueKind == JsonValueKind.Number
            && schemaVersionElement.TryGetInt32(out var schemaVersion)
            && schemaVersion > CurrentSchemaVersion)
        {
            throw new NotSupportedException($"Schema version {schemaVersion} is newer than supported version {CurrentSchemaVersion}.");
        }

        return JsonSerializer.Deserialize<AutoflowPackage>(json, Options)
            ?? throw new JsonException("Autoflow package JSON did not contain an object.");
    }

    public static string Serialize(AutoflowPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        return JsonSerializer.Serialize(package, Options);
    }
}