using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using AutoTinyClone.Components;
using AutoTinyClone.Service.Contracts;

namespace AutoTinyClone.Service;

public sealed class PreviewService
{
    public PreviewResponse Preview(FlowPreviewRequest request)
    {
        var scope = string.IsNullOrWhiteSpace(request.Scope) ? "local" : request.Scope.Trim();
        var flowJson = request.Flow.ValueKind == JsonValueKind.Undefined
            ? "{}"
            : request.Flow.GetRawText();
        var flow = FlowInvocationParser.Parse(flowJson);
        var isPureSafe = FlowInvocationParser.IsPureSafe(flow, BuiltInComponentRegistry.Default);
        var riskIds = isPureSafe
            ? Array.Empty<string>()
            : ["automation.execute"];
        var planHash = CreatePlanHash(scope, flowJson, riskIds);
        var planId = $"plan_{Guid.NewGuid():N}";

        return new PreviewResponse(planId, planHash, HasSideEffects: !isPureSafe, scope, riskIds);
    }

    internal static string CreatePlanHash(string scope, string flowJson, IReadOnlyList<string> riskIds)
    {
        var canonical = JsonSerializer.Serialize(new
        {
            Scope = scope,
            Flow = flowJson,
            RiskIds = riskIds.OrderBy(riskId => riskId, StringComparer.Ordinal).ToArray()
        });
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return $"sha256:{Convert.ToHexString(hash).ToLowerInvariant()}";
    }
}