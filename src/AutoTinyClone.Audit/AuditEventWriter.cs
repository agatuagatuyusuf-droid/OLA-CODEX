namespace AutoTinyClone.Audit;

public interface AuditEventWriter
{
    ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default);
}