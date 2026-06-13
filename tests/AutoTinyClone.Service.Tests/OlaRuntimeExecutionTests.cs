using System.Text.Json;

using AutoTinyClone.Components;
using AutoTinyClone.Service.Contracts;

namespace AutoTinyClone.Service.Tests;

public sealed class OlaRuntimeExecutionTests
{
    [Fact]
    public async Task Execution_queue_injects_configured_ola_runtime_and_records_invocation_evidence()
    {
        var events = new RunEventStream();
        var queue = new ExecutionQueue(events);
        string flowJson = JsonSerializer.Serialize(new
        {
            invocations = new[]
            {
                new
                {
                    name = "ola-find-window",
                    parameters = new
                    {
                        className = "",
                        title = "计算器"
                    }
                }
            }
        });
        var plan = new PlanRecord(
            "plan-ola-mock",
            "sha256:ola-mock",
            "desktop.workbench",
            ["automation.execute"],
            flowJson,
            IsLocked: true);

        RunResponse run = await queue.ExecuteAsync(plan, hasApproval: true, OlaRuntimeOptions.Mock);

        Assert.Equal("completed", run.Status);
        EvidenceResponse? evidence = queue.GetEvidence(run.RunId);
        Assert.NotNull(evidence);
        Assert.Contains(evidence!.Items, item => item.StartsWith("ola.invocation:ola/", StringComparison.Ordinal));
        Assert.Contains(events.GetEvents(run.RunId), item => item.Type == "completed");
    }
}