namespace AutoTinyClone.Audit;

public sealed class InMemoryAuditEventWriter : AuditEventWriter
{
    private readonly List<AuditEvent> events = [];

    public IReadOnlyList<AuditEvent> Events => events;

    public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);
        cancellationToken.ThrowIfCancellationRequested();

        events.Add(Redact(auditEvent));
        return ValueTask.CompletedTask;
    }

    private static AuditEvent Redact(AuditEvent auditEvent)
    {
        var safeProperties = auditEvent.Properties.ToDictionary(
            pair => pair.Key,
            pair => ShouldRedact(pair.Key, pair.Value) ? "[REDACTED]" : pair.Value,
            StringComparer.Ordinal);

        return auditEvent with
        {
            Properties = safeProperties
        };
    }

    private static bool ShouldRedact(string key, string value)
    {
        if (ContainsSensitiveKey(key))
        {
            return true;
        }

        return value.StartsWith("sk-", StringComparison.OrdinalIgnoreCase)
            || value.Contains("secret", StringComparison.OrdinalIgnoreCase)
            || value.Contains("password", StringComparison.OrdinalIgnoreCase);
    }

    private static bool ContainsSensitiveKey(string key)
    {
        return key.Contains("secret", StringComparison.OrdinalIgnoreCase)
            || key.Contains("password", StringComparison.OrdinalIgnoreCase)
            || key.Contains("token", StringComparison.OrdinalIgnoreCase)
            || key.Contains("key", StringComparison.OrdinalIgnoreCase)
            || key.Contains("credential", StringComparison.OrdinalIgnoreCase)
            || key.Contains("cookie", StringComparison.OrdinalIgnoreCase)
            || key.Contains("authorization", StringComparison.OrdinalIgnoreCase);
    }
}