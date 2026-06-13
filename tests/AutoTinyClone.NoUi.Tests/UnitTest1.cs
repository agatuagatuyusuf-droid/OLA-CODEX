using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using AutoTinyClone.Audit;

namespace AutoTinyClone.NoUi.Tests;

public sealed class AuditEventTests
{
    [Fact]
    public async Task Audit_event_schema_contains_required_fields_and_hashes_target_token()
    {
        var writer = new InMemoryAuditEventWriter();
        var targetTokenHash = EvidenceRecordHasher.HashTargetToken("window:Calculator");

        await writer.WriteAsync(new AuditEvent(
            EventId: "evt-001",
            TimestampUtc: new DateTimeOffset(2026, 6, 8, 12, 0, 0, TimeSpan.Zero),
            Category: "noui",
            Action: "external-resource-requested",
            Decision: "denied",
            RiskLevel: "R4",
            TargetTokenHash: targetTokenHash,
            EvidenceRecordHash: EvidenceRecordHasher.HashEvidenceRecord("evidence:001"),
            Message: "No-UI safety denied request",
            Properties: new Dictionary<string, string>
            {
                ["targetToken"] = "window:Calculator",
                ["apiKey"] = "sk-live-secret-value"
            }));

        var json = JsonSerializer.Serialize(writer.Events.Single());
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal("evt-001", root.GetProperty("eventId").GetString());
        Assert.Equal("2026-06-08T12:00:00+00:00", root.GetProperty("timestampUtc").GetString());
        Assert.Equal("noui", root.GetProperty("category").GetString());
        Assert.Equal("external-resource-requested", root.GetProperty("action").GetString());
        Assert.Equal("denied", root.GetProperty("decision").GetString());
        Assert.Equal("R4", root.GetProperty("riskLevel").GetString());
        Assert.Equal(targetTokenHash, root.GetProperty("targetTokenHash").GetString());
        Assert.True(root.TryGetProperty("evidenceRecordHash", out _));

        var properties = root.GetProperty("properties");
        Assert.Equal("[REDACTED]", properties.GetProperty("apiKey").GetString());
        Assert.Equal("[REDACTED]", properties.GetProperty("targetToken").GetString());
        Assert.DoesNotContain("sk-live-secret-value", json);
        Assert.DoesNotContain("window:Calculator", json);
    }

    [Fact]
    public void Target_token_hash_is_stable_sha256_and_does_not_reveal_token()
    {
        var hash = EvidenceRecordHasher.HashTargetToken("adb:device-serial-1234");
        var expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("adb:device-serial-1234")))
            .ToLowerInvariant();

        Assert.Equal(expected, hash);
        Assert.Equal(hash, EvidenceRecordHasher.HashTargetToken("adb:device-serial-1234"));
        Assert.DoesNotContain("device-serial", hash);
    }
}

public sealed class NoUiSafetyReportBuilderTests
{
    [Fact]
    public void Default_no_ui_report_denies_all_real_external_capabilities()
    {
        var report = new NoUiSafetyReportBuilder().Build();

        Assert.False(report.AllowsRealKeyboardInput);
        Assert.False(report.AllowsRealMouseInput);
        Assert.False(report.AllowsWindowAccess);
        Assert.False(report.AllowsAdb);
        Assert.False(report.AllowsProcessLaunch);
        Assert.False(report.AllowsNetwork);
        Assert.False(report.AllowsBrowser);
        Assert.False(report.AllowsClipboard);
        Assert.False(report.IsApproved);
        Assert.Contains(report.Findings, finding => finding.Contains("keyboard", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(report.Findings, finding => finding.Contains("clipboard", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("R3")]
    [InlineData("R4")]
    [InlineData("R5")]
    public void High_risk_external_resource_without_approval_fails_closed_and_is_audited(string riskLevel)
    {
        var writer = new InMemoryAuditEventWriter();
        var plan = new ExternalResourcePlanBuilder()
            .WithResourceKind("browser")
            .WithRiskLevel(riskLevel)
            .WithTargetToken("https://example.test")
            .Build();

        var report = new NoUiSafetyReportBuilder(writer)
            .AddExternalResourcePlan(plan)
            .Build();

        Assert.False(report.IsApproved);
        Assert.Contains(report.Findings, finding => finding.Contains("approval", StringComparison.OrdinalIgnoreCase));
        var auditEvent = Assert.Single(writer.Events);
        Assert.Equal("denied", auditEvent.Decision);
        Assert.Equal(riskLevel, auditEvent.RiskLevel);
        Assert.Equal(EvidenceRecordHasher.HashTargetToken("https://example.test"), auditEvent.TargetTokenHash);
    }
}

public sealed class CompletionAuditTests
{
    [Theory]
    [InlineData("pending")]
    [InlineData("failed")]
    [InlineData("waitingExternal")]
    public void Completion_audit_fails_for_non_completed_statuses(string status)
    {
        var result = CompletionAudit.Evaluate(new CompletionAudit(
            Status: status,
            EvidenceRecordHashes: ["evidence-hash"],
            HasHighRiskNoUiTests: true));

        Assert.False(result.CanComplete);
        Assert.Contains(result.Findings, finding => finding.Contains(status, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Completion_audit_fails_when_evidence_is_missing()
    {
        var result = CompletionAudit.Evaluate(new CompletionAudit(
            Status: "completed",
            EvidenceRecordHashes: [],
            HasHighRiskNoUiTests: true));

        Assert.False(result.CanComplete);
        Assert.Contains(result.Findings, finding => finding.Contains("evidence", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Completion_audit_fails_when_high_risk_tests_are_missing()
    {
        var result = CompletionAudit.Evaluate(new CompletionAudit(
            Status: "completed",
            EvidenceRecordHashes: ["evidence-hash"],
            HasHighRiskNoUiTests: false));

        Assert.False(result.CanComplete);
        Assert.Contains(result.Findings, finding => finding.Contains("high-risk", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Completion_audit_passes_only_when_status_evidence_and_high_risk_tests_are_present()
    {
        var result = CompletionAudit.Evaluate(new CompletionAudit(
            Status: "completed",
            EvidenceRecordHashes: ["evidence-hash"],
            HasHighRiskNoUiTests: true));

        Assert.True(result.CanComplete);
        Assert.Empty(result.Findings);
    }
}

public sealed class PrivateFormatIndependenceGateTests
{
    [Fact]
    public void Repository_does_not_depend_on_private_autotiny_formats_or_endpoints()
    {
        var repositoryRoot = FindRepositoryRoot();
        var searchRoots = new[] { "src", "tests", "docs", "samples" };
        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".cs",
            ".csproj",
            ".json",
            ".md"
        };
        var forbiddenTexts = new[]
        {
            "auto" + "tiny" + ".db",
            "private " + "." + "tiny",
            "encrypted " + "." + "tiny",
            "license" + "-server",
            "internal" + "-autotiny-endpoint"
        };

        var files = searchRoots
            .Select(root => Path.Combine(repositoryRoot, root))
            .Where(Directory.Exists)
            .SelectMany(root => Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
            .Where(path => extensions.Contains(Path.GetExtension(path)))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

        foreach (var file in files)
        {
            var contents = File.ReadAllText(file);
            foreach (var forbiddenText in forbiddenTexts)
            {
                Assert.DoesNotContain(forbiddenText, contents, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    private static string FindRepositoryRoot([CallerFilePath] string sourceFilePath = "")
    {
        var configuredRoot = Environment.GetEnvironmentVariable("AUTOTINYCLONE_REPOSITORY_ROOT");
        if (!string.IsNullOrWhiteSpace(configuredRoot)
            && File.Exists(Path.Combine(configuredRoot, "AutoTinyClone.sln")))
        {
            return configuredRoot;
        }

        var startDirectory = string.IsNullOrWhiteSpace(sourceFilePath)
            ? AppContext.BaseDirectory
            : Path.GetDirectoryName(sourceFilePath) ?? AppContext.BaseDirectory;
        var directory = new DirectoryInfo(startDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AutoTinyClone.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate AutoTinyClone.sln.");
    }
}