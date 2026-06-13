using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using AutoTinyClone.Core;
using AutoTinyClone.Service.Security;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace AutoTinyClone.Service.Tests;

public sealed class ServiceApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string TokenHeader = "X-AutoTinyClone-Token";
    private const string UiApprovalTokenHeader = "X-AutoTinyClone-Ui-Approval-Token";
    private const string Token = "dev-token";
    private const string UiApprovalToken = "ui-approval-dev-token";
    private readonly WebApplicationFactory<Program> _baseFactory;
    private readonly WebApplicationFactory<Program> _factory;

    public ServiceApiTests(WebApplicationFactory<Program> factory)
    {
        _baseFactory = CreateFactoryWithTestLoopback(factory);
        _factory = CreateFactoryWithTokens(_baseFactory);
    }

    [Fact]
    public async Task Health_does_not_require_token()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("ok", document.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Protected_endpoint_without_token_is_rejected()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/components");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Public_development_token_is_rejected_unless_explicitly_configured()
    {
        using var client = _baseFactory.CreateClient();
        client.DefaultRequestHeaders.Add(TokenHeader, Token);

        using var response = await client.GetAsync("/components");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Public_development_ui_approval_token_is_rejected_unless_explicitly_configured()
    {
        using var client = _baseFactory.CreateClient();
        client.DefaultRequestHeaders.Add(UiApprovalTokenHeader, UiApprovalToken);

        using var response = await client.PostAsJsonAsync("/approval-challenges/plan-dev/grant", new
        {
            PlanId = "plan-dev",
            PlanHash = "sha256:dev",
            RiskIds = new[] { "automation.execute" },
            Scope = "desktop"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Preview_returns_approval_required_plan_for_unknown_desktop_shape()
    {
        using var client = CreateAuthorizedClient();

        using var response = await client.PostAsJsonAsync("/flows/preview", new
        {
            Flow = new
            {
                Name = "sample",
                Steps = new[] { "open-calculator", "inspect-window" }
            },
            Scope = "desktop"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var preview = await response.Content.ReadFromJsonAsync<PreviewResponse>();
        Assert.NotNull(preview);
        Assert.True(preview!.HasSideEffects);
        Assert.False(string.IsNullOrWhiteSpace(preview.PlanId));
        Assert.False(string.IsNullOrWhiteSpace(preview.PlanHash));
        Assert.Contains("automation.execute", preview.RiskIds);
    }

    [Fact]
    public async Task Validate_locks_plan_id_to_plan_hash()
    {
        using var client = CreateAuthorizedClient();
        var preview = await CreatePreviewAsync(client);

        using var validResponse = await client.PostAsJsonAsync("/flows/validate", new
        {
            preview.PlanId,
            preview.PlanHash
        });

        Assert.Equal(HttpStatusCode.OK, validResponse.StatusCode);
        var validation = await validResponse.Content.ReadFromJsonAsync<ValidationResponse>();
        Assert.NotNull(validation);
        Assert.True(validation!.IsLocked);

        using var mismatchResponse = await client.PostAsJsonAsync("/flows/validate", new
        {
            preview.PlanId,
            PlanHash = "sha256:not-the-same"
        });

        Assert.Equal(HttpStatusCode.Conflict, mismatchResponse.StatusCode);
    }

    [Fact]
    public async Task Run_rejects_unknown_plan_and_mismatched_hash()
    {
        using var client = CreateAuthorizedClient();
        var preview = await CreatePreviewAsync(client);

        using var unknownResponse = await client.PostAsJsonAsync("/runs", new
        {
            PlanId = "plan-missing",
            preview.PlanHash
        });

        Assert.Equal(HttpStatusCode.NotFound, unknownResponse.StatusCode);

        using var mismatchResponse = await client.PostAsJsonAsync("/runs", new
        {
            preview.PlanId,
            PlanHash = "sha256:not-the-same"
        });

        Assert.Equal(HttpStatusCode.Conflict, mismatchResponse.StatusCode);
    }

    [Fact]
    public async Task Run_requires_validation_then_approval_before_execution()
    {
        using var client = CreateAuthorizedClient();
        var preview = await CreatePreviewAsync(client);

        using var unvalidatedRun = await client.PostAsJsonAsync("/runs", new
        {
            preview.PlanId,
            preview.PlanHash
        });

        Assert.Equal(HttpStatusCode.Conflict, unvalidatedRun.StatusCode);

        using var validateResponse = await client.PostAsJsonAsync("/flows/validate", new
        {
            preview.PlanId,
            preview.PlanHash
        });
        validateResponse.EnsureSuccessStatusCode();

        using var waitingResponse = await client.PostAsJsonAsync("/runs", new
        {
            preview.PlanId,
            preview.PlanHash
        });

        Assert.Equal(HttpStatusCode.Accepted, waitingResponse.StatusCode);
        using (var waitingDocument = await JsonDocument.ParseAsync(await waitingResponse.Content.ReadAsStreamAsync()))
        {
            Assert.Equal("waiting_approval", waitingDocument.RootElement.GetProperty("status").GetString());
        }

        client.DefaultRequestHeaders.Remove(TokenHeader);
        client.DefaultRequestHeaders.Add(UiApprovalTokenHeader, UiApprovalToken);
        using var approvalResponse = await client.PostAsJsonAsync($"/approval-challenges/{preview.PlanId}/grant", new
        {
            preview.PlanId,
            preview.PlanHash,
            RiskIds = preview.RiskIds,
            Scope = "desktop"
        });
        approvalResponse.EnsureSuccessStatusCode();

        client.DefaultRequestHeaders.Remove(UiApprovalTokenHeader);
        client.DefaultRequestHeaders.Add(TokenHeader, Token);
        using var runResponse = await client.PostAsJsonAsync("/runs", new
        {
            preview.PlanId,
            preview.PlanHash
        });

        Assert.Equal(HttpStatusCode.OK, runResponse.StatusCode);
        var run = await runResponse.Content.ReadFromJsonAsync<RunResponse>();
        Assert.NotNull(run);
        Assert.Equal("failed", run!.Status);

        using var eventsResponse = await client.GetAsync("/runs/events");
        eventsResponse.EnsureSuccessStatusCode();
        var eventJson = await eventsResponse.Content.ReadAsStringAsync();
        Assert.Contains("failed", eventJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not executable", eventJson, StringComparison.OrdinalIgnoreCase);

        using var evidenceResponse = await client.GetAsync($"/runs/{run.RunId}/evidence");
        evidenceResponse.EnsureSuccessStatusCode();
        var evidence = await evidenceResponse.Content.ReadFromJsonAsync<EvidenceResponse>();
        Assert.NotNull(evidence);
        Assert.Contains(evidence!.Items, item => item.Contains("failures/", StringComparison.OrdinalIgnoreCase));

        using var auditResponse = await client.GetAsync("/audit");
        auditResponse.EnsureSuccessStatusCode();
        var auditJson = await auditResponse.Content.ReadAsStringAsync();
        Assert.Contains("run", auditJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Run_executes_pure_safe_flow_without_approval_and_records_evidence()
    {
        using var client = CreateAuthorizedClient();

        using var previewResponse = await client.PostAsJsonAsync("/flows/preview", new
        {
            Flow = new
            {
                Invocations = new[]
                {
                    new
                    {
                        Name = "log",
                        Parameters = new { Message = "pure service execution" }
                    }
                }
            },
            Scope = "local"
        });
        previewResponse.EnsureSuccessStatusCode();
        var preview = await previewResponse.Content.ReadFromJsonAsync<PreviewResponse>();
        Assert.NotNull(preview);
        Assert.False(preview!.HasSideEffects);
        Assert.DoesNotContain("automation.execute", preview.RiskIds);

        using var validateResponse = await client.PostAsJsonAsync("/flows/validate", new
        {
            preview.PlanId,
            preview.PlanHash
        });
        validateResponse.EnsureSuccessStatusCode();

        using var runResponse = await client.PostAsJsonAsync("/runs", new
        {
            preview.PlanId,
            preview.PlanHash
        });

        Assert.Equal(HttpStatusCode.OK, runResponse.StatusCode);
        var run = await runResponse.Content.ReadFromJsonAsync<RunResponse>();
        Assert.NotNull(run);
        Assert.Equal("completed", run!.Status);

        using var eventsResponse = await client.GetAsync($"/runs/{run.RunId}/events");
        eventsResponse.EnsureSuccessStatusCode();
        var eventsJson = await eventsResponse.Content.ReadAsStringAsync();
        Assert.Contains("executing", eventsJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("completed", eventsJson, StringComparison.OrdinalIgnoreCase);

        using var evidenceResponse = await client.GetAsync($"/runs/{run.RunId}/evidence");
        evidenceResponse.EnsureSuccessStatusCode();
        var evidence = await evidenceResponse.Content.ReadFromJsonAsync<EvidenceResponse>();
        Assert.NotNull(evidence);
        var item = Assert.Single(evidence!.Items);
        Assert.Contains("logs/", item, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Approved_runtime_invocation_executes_through_manifest_placeholder_without_real_side_effects()
    {
        using var client = CreateAuthorizedClient();

        using var previewResponse = await client.PostAsJsonAsync("/flows/preview", new
        {
            Flow = new
            {
                Invocations = new[]
                {
                    new
                    {
                        Name = "run-process",
                        Parameters = new { FileName = "cmd.exe", Arguments = "/c echo blocked" }
                    }
                }
            },
            Scope = "local"
        });
        previewResponse.EnsureSuccessStatusCode();
        var preview = await previewResponse.Content.ReadFromJsonAsync<PreviewResponse>();
        Assert.NotNull(preview);
        Assert.Contains("automation.execute", preview!.RiskIds);

        using var validateResponse = await client.PostAsJsonAsync("/flows/validate", new
        {
            preview.PlanId,
            preview.PlanHash
        });
        validateResponse.EnsureSuccessStatusCode();

        using var waitingResponse = await client.PostAsJsonAsync("/runs", new
        {
            preview.PlanId,
            preview.PlanHash
        });
        Assert.Equal(HttpStatusCode.Accepted, waitingResponse.StatusCode);

        client.DefaultRequestHeaders.Remove(TokenHeader);
        client.DefaultRequestHeaders.Add(UiApprovalTokenHeader, UiApprovalToken);
        using var approvalResponse = await client.PostAsJsonAsync($"/approval-challenges/{preview.PlanId}/grant", new
        {
            preview.PlanId,
            preview.PlanHash,
            RiskIds = preview.RiskIds,
            Scope = "local"
        });
        approvalResponse.EnsureSuccessStatusCode();

        client.DefaultRequestHeaders.Remove(UiApprovalTokenHeader);
        client.DefaultRequestHeaders.Add(TokenHeader, Token);
        using var runResponse = await client.PostAsJsonAsync("/runs", new
        {
            preview.PlanId,
            preview.PlanHash
        });

        Assert.Equal(HttpStatusCode.OK, runResponse.StatusCode);
        var run = await runResponse.Content.ReadFromJsonAsync<RunResponse>();
        Assert.NotNull(run);
        Assert.Equal("failed", run!.Status);

        using var evidenceResponse = await client.GetAsync($"/runs/{run.RunId}/evidence");
        evidenceResponse.EnsureSuccessStatusCode();
        var evidence = await evidenceResponse.Content.ReadFromJsonAsync<EvidenceResponse>();
        Assert.NotNull(evidence);
        Assert.Contains(evidence!.Items, item => item.Contains("failures/", StringComparison.OrdinalIgnoreCase));

        using var auditResponse = await client.GetAsync("/audit/completion");
        auditResponse.EnsureSuccessStatusCode();
        using var auditDocument = await JsonDocument.ParseAsync(await auditResponse.Content.ReadAsStreamAsync());
        Assert.True(auditDocument.RootElement.GetProperty("failed").GetInt32() > 0);
    }

    [Fact]
    public async Task Components_endpoint_returns_built_in_registry_with_risk_metadata()
    {
        using var client = CreateAuthorizedClient();

        using var response = await client.GetAsync("/components");

        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var components = document.RootElement.EnumerateArray().ToArray();
        var log = components.Single(component => component.GetProperty("id").GetString() == "log");
        var fileWrite = components.Single(component => component.GetProperty("id").GetString() == "file-write");
        var euler = components.Single(component => component.GetProperty("id").GetString() == "euler-window-plugin");
        var colorDetect = components.Single(component => component.GetProperty("id").GetString() == "color-detect");

        Assert.Equal("VerifiedPure", log.GetProperty("verification").GetString());
        Assert.Equal("High", fileWrite.GetProperty("riskLevel").GetString());
        Assert.Equal("FileSystem", fileWrite.GetProperty("target").GetString());
        Assert.False(string.IsNullOrWhiteSpace(euler.GetProperty("name").GetString()));
        Assert.Equal("ManifestOnly", euler.GetProperty("verification").GetString());
        Assert.False(string.IsNullOrWhiteSpace(colorDetect.GetProperty("name").GetString()));
        Assert.Equal("ManifestOnly", colorDetect.GetProperty("verification").GetString());
    }

    [Fact]
    public async Task Capabilities_endpoint_declares_native_ola_and_autotiny_capabilities()
    {
        using var client = CreateAuthorizedClient();

        using var response = await client.GetAsync("/capabilities");

        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var capabilities = document.RootElement.EnumerateArray().ToArray();
        var ola = capabilities.Single(capability => capability.GetProperty("id").GetString() == "ola-native-runtime");
        var selenium = capabilities.Single(capability => capability.GetProperty("id").GetString() == "autotiny-selenium");

        Assert.Contains("DLL/COM", ola.GetProperty("description").GetString(), StringComparison.Ordinal);
        Assert.Contains("Unavailable", ola.GetProperty("description").GetString(), StringComparison.Ordinal);
        Assert.Equal("automation.execute", ola.GetProperty("riskId").GetString());
        Assert.Equal("automation.execute", selenium.GetProperty("riskId").GetString());
    }

    [Fact]
    public async Task Package_endpoints_save_load_and_list_using_persistence_repository()
    {
        using var factory = CreateFactoryWithStorage();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TokenHeader, Token);
        var package = CreatePackage("pkg-service");

        using var saveResponse = await client.PostAsJsonAsync("/packages", package);
        Assert.Equal(HttpStatusCode.OK, saveResponse.StatusCode);
        using (var saveDocument = await JsonDocument.ParseAsync(await saveResponse.Content.ReadAsStreamAsync()))
        {
            Assert.Equal("pkg-service", saveDocument.RootElement.GetProperty("packageId").GetString());
            Assert.Equal("saved", saveDocument.RootElement.GetProperty("status").GetString());
        }

        using var loadResponse = await client.GetAsync("/packages/pkg-service");
        loadResponse.EnsureSuccessStatusCode();
        var loaded = await loadResponse.Content.ReadFromJsonAsync<AutoflowPackage>();
        Assert.NotNull(loaded);
        Assert.Equal("pkg-service", loaded!.PackageId);
        Assert.Equal("Service Package", loaded.Metadata?.Name);

        using var listResponse = await client.GetAsync("/packages");
        listResponse.EnsureSuccessStatusCode();
        var listJson = await listResponse.Content.ReadAsStringAsync();
        Assert.Contains("pkg-service", listJson, StringComparison.Ordinal);
        Assert.Contains("Service Package", listJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Approval_challenge_grant_requires_matching_plan_id()
    {
        using var client = CreateAuthorizedClient();
        var preview = await CreatePreviewAsync(client);

        using var validateResponse = await client.PostAsJsonAsync("/flows/validate", new
        {
            preview.PlanId,
            preview.PlanHash
        });
        validateResponse.EnsureSuccessStatusCode();

        using var unauthorizedGrant = await client.PostAsJsonAsync($"/approval-challenges/{preview.PlanId}/grant", new
        {
            preview.PlanId,
            preview.PlanHash,
            RiskIds = preview.RiskIds,
            Scope = "desktop"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, unauthorizedGrant.StatusCode);

        client.DefaultRequestHeaders.Remove(TokenHeader);
        client.DefaultRequestHeaders.Add(UiApprovalTokenHeader, UiApprovalToken);

        using var mismatchResponse = await client.PostAsJsonAsync("/approval-challenges/different-plan/grant", new
        {
            preview.PlanId,
            preview.PlanHash,
            RiskIds = preview.RiskIds,
            Scope = "desktop"
        });

        Assert.Equal(HttpStatusCode.Conflict, mismatchResponse.StatusCode);

        using var grantResponse = await client.PostAsJsonAsync($"/approval-challenges/{preview.PlanId}/grant", new
        {
            preview.PlanId,
            preview.PlanHash,
            RiskIds = preview.RiskIds,
            Scope = "desktop"
        });

        Assert.Equal(HttpStatusCode.OK, grantResponse.StatusCode);
    }

    [Fact]
    public async Task Audit_completion_endpoint_reports_service_runtime_enabled_status()
    {
        using var client = CreateAuthorizedClient();

        using var response = await client.GetAsync("/audit/completion");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("service-runtime-enabled", document.RootElement.GetProperty("status").GetString());
        Assert.Equal(0, document.RootElement.GetProperty("pending").GetInt32());
        Assert.Equal(0, document.RootElement.GetProperty("failed").GetInt32());
        Assert.Equal(0, document.RootElement.GetProperty("waitingExternal").GetInt32());
    }

    [Fact]
    public async Task Completed_or_failed_runs_cannot_be_cancelled_after_the_fact()
    {
        using var client = CreateAuthorizedClient();
        var preview = await CreatePurePreviewAsync(client);

        using var validateResponse = await client.PostAsJsonAsync("/flows/validate", new
        {
            preview.PlanId,
            preview.PlanHash
        });
        validateResponse.EnsureSuccessStatusCode();

        using var runResponse = await client.PostAsJsonAsync("/runs", new
        {
            preview.PlanId,
            preview.PlanHash
        });
        runResponse.EnsureSuccessStatusCode();
        var run = await runResponse.Content.ReadFromJsonAsync<RunResponse>();
        Assert.NotNull(run);
        Assert.Equal("completed", run!.Status);

        using var cancelResponse = await client.PostAsync($"/runs/{run.RunId}/cancel", content: null);
        Assert.Equal(HttpStatusCode.Conflict, cancelResponse.StatusCode);

        using var eventsResponse = await client.GetAsync($"/runs/{run.RunId}/events");
        eventsResponse.EnsureSuccessStatusCode();
        var eventsJson = await eventsResponse.Content.ReadAsStringAsync();
        Assert.Contains("completed", eventsJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cancelled", eventsJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Loopback_middleware_rejects_non_loopback_remote_address()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.10");
        var calledNext = false;
        var middleware = new LoopbackOnlyMiddleware(_ =>
        {
            calledNext = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        Assert.False(calledNext);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Loopback_middleware_rejects_unknown_remote_address()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = null;
        var calledNext = false;
        var middleware = new LoopbackOnlyMiddleware(_ =>
        {
            calledNext = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        Assert.False(calledNext);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    private HttpClient CreateAuthorizedClient()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(TokenHeader, Token);
        return client;
    }

    private WebApplicationFactory<Program> CreateFactoryWithStorage()
    {
        var root = Path.Combine(Path.GetTempPath(), "AutoTinyClone.Service.Tests", Guid.NewGuid().ToString("N"));
        return _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AutoTinyClone:StorageRoot"] = root
                });
            });
        });
    }

    private static WebApplicationFactory<Program> CreateFactoryWithTokens(WebApplicationFactory<Program> factory)
    {
        return factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AutoTinyClone:ServiceToken"] = Token,
                    ["AutoTinyClone:UiApprovalToken"] = UiApprovalToken
                });
            });
        });
    }

    private static WebApplicationFactory<Program> CreateFactoryWithTestLoopback(WebApplicationFactory<Program> factory)
    {
        return factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AutoTinyClone:AllowUnknownLoopbackAddress"] = "true"
                });
            });
        });
    }

    private static async Task<PreviewResponse> CreatePreviewAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/flows/preview", new
        {
            Flow = new
            {
                Name = "sample",
                Steps = new[] { "open-calculator" }
            },
            Scope = "desktop"
        });

        response.EnsureSuccessStatusCode();
        var preview = await response.Content.ReadFromJsonAsync<PreviewResponse>();
        Assert.NotNull(preview);
        return preview!;
    }

    private static async Task<PreviewResponse> CreatePurePreviewAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/flows/preview", new
        {
            Flow = new
            {
                Invocations = new[]
                {
                    new
                    {
                        Name = "log",
                        Parameters = new { Message = "cancel regression" }
                    }
                }
            },
            Scope = "local"
        });

        response.EnsureSuccessStatusCode();
        var preview = await response.Content.ReadFromJsonAsync<PreviewResponse>();
        Assert.NotNull(preview);
        return preview!;
    }

    private sealed record PreviewResponse(string PlanId, string PlanHash, bool HasSideEffects, string[] RiskIds);

    private sealed record ValidationResponse(string PlanId, string PlanHash, bool IsLocked);

    private sealed record RunResponse(string RunId, string PlanId, string Status);

    private sealed record EvidenceResponse(string RunId, string[] Items);

    private static AutoflowPackage CreatePackage(string id)
    {
        return new AutoflowPackage
        {
            PackageId = id,
            Metadata = new PackageMetadata { Name = "Service Package", Version = "1.0.0" },
            Nodes =
            [
                new ProjectNode { NodeId = "root", Kind = ProjectNodeKinds.Flow, Name = "Root" }
            ],
            ExecutionProfile = new ExecutionProfile { EntrypointNodeId = "root" }
        };
    }
}