using System.Collections.Concurrent;

using AutoTinyClone.Components;
using AutoTinyClone.Service.Contracts;

namespace AutoTinyClone.Service;

public sealed class ExecutionQueue
{
    private readonly ConcurrentDictionary<string, RunState> _runs = new(StringComparer.Ordinal);
    private readonly RunEventStream _eventStream;

    public ExecutionQueue(RunEventStream eventStream)
    {
        _eventStream = eventStream;
    }

    public RunResponse Enqueue(PlanRecord plan)
    {
        var runId = $"run_{Guid.NewGuid():N}";
        var state = new RunState(runId, plan.PlanId, plan.PlanHash, "queued", []);
        _runs[runId] = state;
        _eventStream.Append(runId, "queued", "Run queued. No automation has been executed.");
        return new RunResponse(runId, plan.PlanId, state.Status);
    }

    public async Task<RunResponse> ExecuteAsync(
        PlanRecord plan,
        bool hasApproval,
        OlaRuntimeOptions? olaOptions = null,
        CancellationToken cancellationToken = default)
    {
        var runId = $"run_{Guid.NewGuid():N}";
        var state = new RunState(runId, plan.PlanId, plan.PlanHash, "queued", []);
        _runs[runId] = state;
        _eventStream.Append(runId, "queued", "Run accepted for service runtime execution.");

        var parsedFlow = FlowInvocationParser.Parse(plan.FlowJson);
        var evidenceWriter = new InMemoryEvidenceWriter();
        if (!parsedFlow.IsKnownShape)
        {
            const string reason = "Flow shape is not executable by the service runtime.";
            await evidenceWriter.WriteAsync(
                $"failures/{runId}.txt",
                reason,
                "failure",
                "Unknown flow shape.",
                cancellationToken);
            var failed = state with
            {
                Status = "failed",
                EvidenceItems = evidenceWriter.Entries
                    .Select(entry => $"{entry.Kind}:{entry.RelativePath}:{entry.Sha256}")
                    .ToArray()
            };
            _runs[runId] = failed;
            _eventStream.Append(runId, "failed", reason);
            return new RunResponse(runId, plan.PlanId, failed.Status);
        }

        if (parsedFlow.Invocations.Count == 0)
        {
            var completedNoop = state with { Status = "completed" };
            _runs[runId] = completedNoop;
            _eventStream.Append(runId, "completed", "Run completed with no executable service invocations.");
            return new RunResponse(runId, plan.PlanId, completedNoop.Status);
        }

        _eventStream.Append(runId, "executing", "Service runtime started.");
        var workingDirectory = Path.Combine(Path.GetTempPath(), "AutoTinyClone", "ServiceRuntime", runId);
        Directory.CreateDirectory(workingDirectory);
        IOlaRuntime? olaRuntime = olaOptions is null ? null : OlaRuntimeFactory.Create(olaOptions);
        OlaExecutionPolicy? olaPolicy = olaOptions is null
            ? null
            : new OlaExecutionPolicy(
                olaOptions.DangerousMode,
                olaOptions.AllowedModules ?? [],
                olaOptions.RequireBackgroundInput,
                olaOptions.RejectForegroundMouseSteal);
        var context = new ComponentExecutionContext(
            Variables: new Dictionary<string, object?>(),
            EvidenceWriter: evidenceWriter,
            ApprovalPolicy: hasApproval ? ApprovalPolicy.AllowAll : ApprovalPolicy.RequireExplicitApproval,
            WorkingDirectory: workingDirectory,
            OlaRuntime: olaRuntime,
            OlaPolicy: olaPolicy);

        var runtime = new FlowRuntime(BuiltInComponentRegistry.Default);
        ComponentResult result;
        try
        {
            result = await runtime.ExecuteAsync(parsedFlow.Invocations, context, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            result = ComponentResult.Failed(exception.Message);
        }
        catch (ArgumentException exception)
        {
            result = ComponentResult.Failed(exception.Message);
        }
        finally
        {
            if (olaRuntime is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }

        if (!result.IsSuccess)
        {
            await evidenceWriter.WriteAsync(
                $"failures/{runId}.txt",
                result.Reason,
                "failure",
                "Runtime component failed.",
                cancellationToken);
        }

        var evidenceItems = evidenceWriter.Entries
            .Select(entry => $"{entry.Kind}:{entry.RelativePath}:{entry.Sha256}")
            .ToArray();
        var status = result.IsSuccess ? "completed" : "failed";
        var completed = state with { Status = status, EvidenceItems = evidenceItems };
        _runs[runId] = completed;
        _eventStream.Append(runId, status, result.IsSuccess ? "Service runtime completed." : result.Reason);
        return new RunResponse(runId, plan.PlanId, completed.Status);
    }

    public RunResponse? Cancel(string runId)
    {
        if (!_runs.TryGetValue(runId, out var state))
        {
            return null;
        }

        if (state.Status is "completed" or "failed" or "cancelled")
        {
            return new RunResponse(state.RunId, state.PlanId, state.Status);
        }

        var cancelled = state with { Status = "cancelled" };
        _runs[runId] = cancelled;
        _eventStream.Append(runId, "cancelled", "Run cancelled before automation execution.");
        return new RunResponse(cancelled.RunId, cancelled.PlanId, cancelled.Status);
    }

    public EvidenceResponse? GetEvidence(string runId)
    {
        if (!_runs.TryGetValue(runId, out var state))
        {
            return null;
        }

        return new EvidenceResponse(runId, state.EvidenceItems);
    }

    internal IReadOnlyList<RunSnapshot> GetRunSnapshots()
    {
        return _runs.Values
            .OrderBy(run => run.RunId, StringComparer.Ordinal)
            .Select(run => new RunSnapshot(run.RunId, run.PlanId, run.PlanHash, run.Status, run.EvidenceItems))
            .ToArray();
    }
}

internal sealed record RunState(string RunId, string PlanId, string PlanHash, string Status, IReadOnlyList<string> EvidenceItems);

internal sealed record RunSnapshot(string RunId, string PlanId, string PlanHash, string Status, IReadOnlyList<string> EvidenceItems);