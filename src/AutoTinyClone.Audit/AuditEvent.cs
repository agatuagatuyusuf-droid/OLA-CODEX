using System.Text.Json.Serialization;

namespace AutoTinyClone.Audit;

public sealed record AuditEvent(
    [property: JsonPropertyName("eventId")] string EventId,
    [property: JsonPropertyName("timestampUtc")] DateTimeOffset TimestampUtc,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("decision")] string Decision,
    [property: JsonPropertyName("riskLevel")] string RiskLevel,
    [property: JsonPropertyName("targetTokenHash")] string TargetTokenHash,
    [property: JsonPropertyName("evidenceRecordHash")] string EvidenceRecordHash,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("properties")] IReadOnlyDictionary<string, string> Properties);