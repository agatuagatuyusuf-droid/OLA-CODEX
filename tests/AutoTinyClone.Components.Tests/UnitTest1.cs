using AutoTinyClone.Components;

namespace AutoTinyClone.Components.Tests;

public class ComponentRuntimeTests
{
    [Fact]
    public void BuiltInComponentsExposeStableManifests()
    {
        var registry = BuiltInComponentRegistry.Default;

        var expected = new Dictionary<string, (string Category, RiskLevel Risk, TargetRequirement Target, VerificationStatus Verification)>
        {
            ["log"] = ("diagnostics", RiskLevel.Low, TargetRequirement.None, VerificationStatus.VerifiedPure),
            ["start"] = ("control", RiskLevel.Low, TargetRequirement.None, VerificationStatus.VerifiedPure),
            ["delay"] = ("timing", RiskLevel.Low, TargetRequirement.None, VerificationStatus.VerifiedPure),
            ["set-variable"] = ("state", RiskLevel.Low, TargetRequirement.None, VerificationStatus.VerifiedPure),
            ["if"] = ("control", RiskLevel.Low, TargetRequirement.None, VerificationStatus.VerifiedPure),
            ["else"] = ("control", RiskLevel.Low, TargetRequirement.None, VerificationStatus.VerifiedPure),
            ["loop"] = ("control", RiskLevel.Low, TargetRequirement.None, VerificationStatus.VerifiedPure),
            ["break"] = ("control", RiskLevel.Low, TargetRequirement.None, VerificationStatus.VerifiedPure),
            ["continue"] = ("control", RiskLevel.Low, TargetRequirement.None, VerificationStatus.VerifiedPure),
            ["stop-flow"] = ("control", RiskLevel.Low, TargetRequirement.None, VerificationStatus.VerifiedPure),
            ["step-group"] = ("control", RiskLevel.Low, TargetRequirement.None, VerificationStatus.VerifiedPure),
            ["transform-text"] = ("data", RiskLevel.Low, TargetRequirement.None, VerificationStatus.VerifiedPure),
            ["json-query"] = ("data", RiskLevel.Low, TargetRequirement.None, VerificationStatus.VerifiedPure),
            ["table-loop"] = ("data", RiskLevel.Low, TargetRequirement.None, VerificationStatus.VerifiedPure),
            ["file-read"] = ("filesystem", RiskLevel.High, TargetRequirement.FileSystem, VerificationStatus.VerifiedRuntime),
            ["file-write"] = ("filesystem", RiskLevel.High, TargetRequirement.FileSystem, VerificationStatus.VerifiedRuntime),
            ["file-delete"] = ("filesystem", RiskLevel.High, TargetRequirement.FileSystem, VerificationStatus.VerifiedRuntime),
            ["http-request"] = ("network", RiskLevel.High, TargetRequirement.Network, VerificationStatus.ManifestOnly),
            ["run-process"] = ("process", RiskLevel.High, TargetRequirement.Process, VerificationStatus.ManifestOnly),
            ["euler-window-plugin"] = ("desktop-vision", RiskLevel.High, TargetRequirement.Desktop, VerificationStatus.ManifestOnly),
            ["screenshot"] = ("desktop-vision", RiskLevel.High, TargetRequirement.Desktop, VerificationStatus.ManifestOnly),
            ["ocr"] = ("desktop-vision", RiskLevel.High, TargetRequirement.Desktop, VerificationStatus.ManifestOnly),
            ["find-image"] = ("desktop-vision", RiskLevel.High, TargetRequirement.Desktop, VerificationStatus.ManifestOnly),
            ["color-detect"] = ("desktop-vision", RiskLevel.High, TargetRequirement.Desktop, VerificationStatus.ManifestOnly),
            ["click"] = ("desktop-input", RiskLevel.High, TargetRequirement.Desktop, VerificationStatus.ManifestOnly),
            ["keyboard-input"] = ("desktop-input", RiskLevel.High, TargetRequirement.Desktop, VerificationStatus.ManifestOnly),
            ["script"] = ("scripting", RiskLevel.High, TargetRequirement.ScriptHost, VerificationStatus.ManifestOnly),
            ["window"] = ("desktop-window", RiskLevel.High, TargetRequirement.Desktop, VerificationStatus.ManifestOnly),
            ["find-window"] = ("desktop-window", RiskLevel.High, TargetRequirement.Desktop, VerificationStatus.ManifestOnly),
            ["bind-window"] = ("desktop-window", RiskLevel.High, TargetRequirement.Desktop, VerificationStatus.ManifestOnly),
            ["window-screenshot"] = ("desktop-window", RiskLevel.High, TargetRequirement.Desktop, VerificationStatus.ManifestOnly),
            ["window-click"] = ("desktop-window", RiskLevel.High, TargetRequirement.Desktop, VerificationStatus.ManifestOnly),
            ["mobile"] = ("mobile", RiskLevel.High, TargetRequirement.Mobile, VerificationStatus.ManifestOnly),
            ["browser"] = ("browser", RiskLevel.High, TargetRequirement.Browser, VerificationStatus.ManifestOnly),
        };

        foreach (var (canonicalName, manifest) in expected)
        {
            var definition = registry.Resolve(canonicalName).Definition;

            Assert.Equal(canonicalName, definition.CanonicalName);
            Assert.Equal("1.0.0", definition.Version);
            Assert.Equal(manifest.Category, definition.Category);
            Assert.Equal(manifest.Risk, definition.Risk.Level);
            Assert.Equal(manifest.Risk >= RiskLevel.High, definition.Risk.RequiresApproval);
            Assert.NotNull(definition.Dependencies);
            Assert.Equal(manifest.Target, definition.TargetRequirement);
            Assert.Equal(manifest.Verification, definition.VerificationStatus);
            Assert.NotNull(definition.Schema);
        }

        Assert.True(registry.Definitions.Count >= expected.Count + 850);
        Assert.True(registry.Definitions.Count(definition => definition.CanonicalName.StartsWith("ola-", StringComparison.Ordinal)) >= 850);
    }

    [Fact]
    public void VisionEulerComponentsExposeOperatorFacingSchemasAndAliases()
    {
        var registry = BuiltInComponentRegistry.Default;

        var euler = registry.Resolve("ou-la").Definition;
        var colorDetect = registry.Resolve("color-recognition").Definition;
        var findImage = registry.Resolve("find-image").Definition;

        Assert.Equal("euler-window-plugin", euler.CanonicalName);
        Assert.Equal(VerificationStatus.ManifestOnly, euler.VerificationStatus);
        Assert.True(euler.Schema.Parameters.ContainsKey("targetRef"));
        Assert.True(euler.Schema.Parameters.ContainsKey("bindingProfile"));
        Assert.True(euler.Schema.Parameters.ContainsKey("captureBackend"));
        Assert.Contains("欧拉", euler.Risk.Reason, StringComparison.Ordinal);
        Assert.Contains(euler.Aliases, alias => alias.Name == "euler-plugin");

        Assert.Equal("color-detect", colorDetect.CanonicalName);
        Assert.True(colorDetect.Schema.Parameters.ContainsKey("targetRef"));
        Assert.True(colorDetect.Schema.Parameters.ContainsKey("roi"));
        Assert.True(colorDetect.Schema.Parameters.ContainsKey("color"));
        Assert.Contains("颜色", colorDetect.Risk.Reason, StringComparison.Ordinal);

        Assert.True(findImage.Schema.Parameters.ContainsKey("targetRef"));
        Assert.True(findImage.Schema.Parameters.ContainsKey("imageRef"));
        Assert.True(findImage.Schema.Parameters.ContainsKey("threshold"));
    }

    [Fact]
    public void RegistryRejectsDuplicateCanonicalNames()
    {
        var first = TestDefinition("log");
        var duplicate = TestDefinition("log");

        Assert.Throws<DuplicateComponentDefinitionException>(() => new BuiltInComponentRegistry([first, duplicate]));
    }

    [Fact]
    public void RegistryRejectsDuplicateActiveAliases()
    {
        var first = TestDefinition("log", aliases: [new ComponentAlias("write-log")]);
        var second = TestDefinition("trace", aliases: [new ComponentAlias("write-log")]);

        Assert.Throws<DuplicateComponentDefinitionException>(() => new BuiltInComponentRegistry([first, second]));
    }

    [Fact]
    public void DeprecatedAliasResolvesWithWarning()
    {
        var registry = new BuiltInComponentRegistry([
            TestDefinition("log", aliases: [new ComponentAlias("print", IsDeprecated: true, Replacement: "log")])
        ]);

        var resolution = registry.Resolve("print");

        Assert.Equal("log", resolution.Definition.CanonicalName);
        var warning = Assert.Single(resolution.Warnings);
        Assert.Contains("deprecated", warning, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("log", warning, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AmbiguousDeprecatedAliasFailsAtResolve()
    {
        var registry = new BuiltInComponentRegistry([
            TestDefinition("log", aliases: [new ComponentAlias("legacy", IsDeprecated: true)]),
            TestDefinition("trace", aliases: [new ComponentAlias("legacy", IsDeprecated: true)])
        ]);

        Assert.Throws<AmbiguousComponentAliasException>(() => registry.Resolve("legacy"));
    }

    [Fact]
    public async Task HighRiskComponentsRequireApproval()
    {
        var evidence = new InMemoryEvidenceWriter();
        var runtime = new FlowRuntime(BuiltInComponentRegistry.Default);
        var context = new ComponentExecutionContext(
            Variables: new Dictionary<string, object?>(),
            EvidenceWriter: evidence,
            ApprovalPolicy: ApprovalPolicy.RequireExplicitApproval,
            WorkingDirectory: Environment.CurrentDirectory);

        var result = await runtime.ExecuteAsync(
            [new ComponentInvocation("file-write", new Dictionary<string, object?> { ["path"] = "out.txt", ["content"] = "unsafe" })],
            context);

        Assert.False(result.IsSuccess);
        Assert.Equal(ComponentResultStatus.ApprovalRequired, result.Status);
        Assert.Contains("approval", result.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(evidence.Entries);
    }

    [Fact]
    public void ContainerRiskIsMaximumChildRisk()
    {
        var runtime = new FlowRuntime(BuiltInComponentRegistry.Default);
        var invocation = new ComponentInvocation(
            "step-group",
            Children:
            [
                new ComponentInvocation("log", new Dictionary<string, object?> { ["message"] = "safe" }),
                new ComponentInvocation("file-write", new Dictionary<string, object?> { ["path"] = "out.txt" })
            ]);

        Assert.Equal(RiskLevel.High, runtime.CalculateRisk(invocation));
    }

    [Fact]
    public async Task RuntimeHonorsLogDisabledAndStopFlow()
    {
        var evidence = new InMemoryEvidenceWriter();
        var runtime = new FlowRuntime(BuiltInComponentRegistry.Default);
        var context = TestContext(evidence);

        var result = await runtime.ExecuteAsync(
            [
                new ComponentInvocation("log", new Dictionary<string, object?> { ["message"] = "first" }),
                new ComponentInvocation("log", new Dictionary<string, object?> { ["message"] = "disabled" }, Disabled: true),
                new ComponentInvocation("stop-flow"),
                new ComponentInvocation("log", new Dictionary<string, object?> { ["message"] = "after stop" })
            ],
            context);

        Assert.True(result.IsSuccess);
        Assert.True(result.ShouldStopFlow);
        var entry = Assert.Single(evidence.Entries);
        Assert.Equal("log", entry.Kind);
        Assert.Contains("first", entry.Content);
    }

    [Theory]
    [InlineData(true, "then branch")]
    [InlineData(false, "else branch")]
    public async Task IfExecutesOnlySelectedBranch(bool condition, string expectedMessage)
    {
        var evidence = new InMemoryEvidenceWriter();
        var runtime = new FlowRuntime(BuiltInComponentRegistry.Default);
        var context = TestContext(evidence);
        context.Variables["runThen"] = condition;

        var result = await runtime.ExecuteAsync(
            [
                new ComponentInvocation(
                    "if",
                    new Dictionary<string, object?> { ["variable"] = "runThen" },
                    Then:
                    [
                        new ComponentInvocation("log", new Dictionary<string, object?> { ["message"] = "then branch" })
                    ],
                    Else:
                    [
                        new ComponentInvocation("log", new Dictionary<string, object?> { ["message"] = "else branch" })
                    ])
            ],
            context);

        Assert.True(result.IsSuccess);
        var entry = Assert.Single(evidence.Entries);
        Assert.Contains(expectedMessage, entry.Content);
    }

    [Fact]
    public async Task FileEvidenceWriterStoresRelativePathAndSha256()
    {
        var root = Path.Combine(Path.GetTempPath(), "AutoTinyClone.Components.Tests", Guid.NewGuid().ToString("N"));
        var writer = new FileEvidenceWriter(root);

        var entry = await writer.WriteAsync("logs/out.txt", "hello");

        Assert.Equal("logs/out.txt", entry.RelativePath);
        Assert.Equal("2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824", entry.Sha256);
        Assert.True(File.Exists(Path.Combine(root, "logs", "out.txt")));

        await Assert.ThrowsAsync<ArgumentException>(() => writer.WriteAsync("../escape.txt", "bad"));
        await Assert.ThrowsAsync<ArgumentException>(() => writer.WriteAsync("/rooted.txt", "bad"));
        await Assert.ThrowsAsync<ArgumentException>(() => writer.WriteAsync("logs/./entry.txt", "bad"));
        await Assert.ThrowsAsync<ArgumentException>(() => writer.WriteAsync("logs//entry.txt", "bad"));
    }

    [Fact]
    public async Task FailedComponentWritesEvidenceReason()
    {
        var evidence = new InMemoryEvidenceWriter();
        var runtime = new FlowRuntime(BuiltInComponentRegistry.Default);

        var result = await runtime.ExecuteAsync([new ComponentInvocation("log")], TestContext(evidence));

        Assert.False(result.IsSuccess);
        Assert.Equal(ComponentResultStatus.Failed, result.Status);
        Assert.Contains("message", result.Reason, StringComparison.OrdinalIgnoreCase);
        var entry = Assert.Single(evidence.Entries);
        Assert.Equal("component.failed", entry.Kind);
        Assert.Contains("message", entry.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("trim", "Hello")]
    [InlineData("upper", "  HELLO  ")]
    [InlineData("lower", "  hello  ")]
    public async Task TransformTextStoresOutputVariable(string mode, string expected)
    {
        var evidence = new InMemoryEvidenceWriter();
        var runtime = new FlowRuntime(BuiltInComponentRegistry.Default);
        var context = TestContext(evidence);

        var result = await runtime.ExecuteAsync(
            [
                new ComponentInvocation(
                    "transform-text",
                    new Dictionary<string, object?>
                    {
                        ["input"] = "  Hello  ",
                        ["mode"] = mode,
                        ["output"] = "text"
                    })
            ],
            context);

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, context.Variables["text"]);
        Assert.Empty(evidence.Entries);
    }

    [Fact]
    public async Task JsonQueryStoresSelectedValue()
    {
        var evidence = new InMemoryEvidenceWriter();
        var runtime = new FlowRuntime(BuiltInComponentRegistry.Default);
        var context = TestContext(evidence);

        var result = await runtime.ExecuteAsync(
            [
                new ComponentInvocation(
                    "json-query",
                    new Dictionary<string, object?>
                    {
                        ["json"] = """{"items":[{"name":"Alpha"},{"name":"Beta"}]}""",
                        ["path"] = "$.items[1].name",
                        ["output"] = "name"
                    })
            ],
            context);

        Assert.True(result.IsSuccess);
        Assert.Equal("Beta", context.Variables["name"]);
        Assert.Empty(evidence.Entries);
    }

    [Fact]
    public async Task FileComponentsWriteReadAndDeleteWithinWorkingDirectoryWhenApproved()
    {
        var root = Path.Combine(Path.GetTempPath(), "AutoTinyClone.Components.Tests", Guid.NewGuid().ToString("N"));
        var evidence = new InMemoryEvidenceWriter();
        var runtime = new FlowRuntime(BuiltInComponentRegistry.Default);
        var context = new ComponentExecutionContext(
            Variables: new Dictionary<string, object?>(),
            EvidenceWriter: evidence,
            ApprovalPolicy: ApprovalPolicy.AllowAll,
            WorkingDirectory: root);

        var write = await runtime.ExecuteAsync(
            [new ComponentInvocation("file-write", new Dictionary<string, object?> { ["path"] = "nested/out.txt", ["content"] = "hello" })],
            context);

        Assert.True(write.IsSuccess);
        Assert.Equal("hello", await File.ReadAllTextAsync(Path.Combine(root, "nested", "out.txt")));

        var read = await runtime.ExecuteAsync(
            [new ComponentInvocation("file-read", new Dictionary<string, object?> { ["path"] = "nested/out.txt", ["output"] = "content" })],
            context);

        Assert.True(read.IsSuccess);
        Assert.Equal("hello", context.Variables["content"]);

        var delete = await runtime.ExecuteAsync(
            [new ComponentInvocation("file-delete", new Dictionary<string, object?> { ["path"] = "nested/out.txt" })],
            context);

        Assert.True(delete.IsSuccess);
        Assert.False(File.Exists(Path.Combine(root, "nested", "out.txt")));
        Assert.Empty(evidence.Entries);
    }

    [Fact]
    public async Task FileComponentsRejectUnsafeRelativePaths()
    {
        var evidence = new InMemoryEvidenceWriter();
        var runtime = new FlowRuntime(BuiltInComponentRegistry.Default);
        var context = new ComponentExecutionContext(
            Variables: new Dictionary<string, object?>(),
            EvidenceWriter: evidence,
            ApprovalPolicy: ApprovalPolicy.AllowAll,
            WorkingDirectory: Environment.CurrentDirectory);

        var result = await runtime.ExecuteAsync(
            [new ComponentInvocation("file-read", new Dictionary<string, object?> { ["path"] = "../escape.txt" })],
            context);

        Assert.False(result.IsSuccess);
        Assert.Equal(ComponentResultStatus.Failed, result.Status);
        Assert.Contains("safe relative", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("start")]
    [InlineData("else")]
    public async Task BasicControlContainersExecuteChildren(string componentName)
    {
        var evidence = new InMemoryEvidenceWriter();
        var runtime = new FlowRuntime(BuiltInComponentRegistry.Default);

        var result = await runtime.ExecuteAsync(
            [
                new ComponentInvocation(
                    componentName,
                    Children: [new ComponentInvocation("log", new Dictionary<string, object?> { ["message"] = componentName })])
            ],
            TestContext(evidence));

        Assert.True(result.IsSuccess);
        var entry = Assert.Single(evidence.Entries);
        Assert.Equal("log", entry.Kind);
        Assert.Equal(componentName, entry.Content);
    }

    [Fact]
    public async Task BreakStopsCurrentLoop()
    {
        var evidence = new InMemoryEvidenceWriter();
        var runtime = new FlowRuntime(BuiltInComponentRegistry.Default);

        var result = await runtime.ExecuteAsync(
            [
                new ComponentInvocation(
                    "loop",
                    new Dictionary<string, object?> { ["count"] = 5 },
                    Children:
                    [
                        new ComponentInvocation("log", new Dictionary<string, object?> { ["message"] = "before" }),
                        new ComponentInvocation("break"),
                        new ComponentInvocation("log", new Dictionary<string, object?> { ["message"] = "after" })
                    ])
            ],
            TestContext(evidence));

        Assert.True(result.IsSuccess);
        var entry = Assert.Single(evidence.Entries);
        Assert.Equal("before", entry.Content);
    }

    [Fact]
    public async Task ContinueSkipsRemainingLoopBody()
    {
        var evidence = new InMemoryEvidenceWriter();
        var runtime = new FlowRuntime(BuiltInComponentRegistry.Default);

        var result = await runtime.ExecuteAsync(
            [
                new ComponentInvocation(
                    "loop",
                    new Dictionary<string, object?> { ["count"] = 3 },
                    Children:
                    [
                        new ComponentInvocation("log", new Dictionary<string, object?> { ["message"] = "before" }),
                        new ComponentInvocation("continue"),
                        new ComponentInvocation("log", new Dictionary<string, object?> { ["message"] = "after" })
                    ])
            ],
            TestContext(evidence));

        Assert.True(result.IsSuccess);
        Assert.Equal(3, evidence.Entries.Count);
        Assert.All(evidence.Entries, entry => Assert.Equal("before", entry.Content));
    }

    [Fact]
    public async Task TableLoopExecutesChildrenForEachRowAndStoresCurrentRow()
    {
        var evidence = new InMemoryEvidenceWriter();
        var runtime = new FlowRuntime(BuiltInComponentRegistry.Default);
        var context = TestContext(evidence);
        var rows = new[]
        {
            new Dictionary<string, object?> { ["name"] = "Alpha" },
            new Dictionary<string, object?> { ["name"] = "Beta" }
        };

        var result = await runtime.ExecuteAsync(
            [
                new ComponentInvocation(
                    "table-loop",
                    new Dictionary<string, object?> { ["rows"] = rows },
                    Children: [new ComponentInvocation("log", new Dictionary<string, object?> { ["message"] = "row" })])
            ],
            context);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, evidence.Entries.Count);
        Assert.Equal(1, context.Variables["rowIndex"]);
        Assert.Same(rows[1], context.Variables["row"]);
    }

    private static ComponentExecutionContext TestContext(IEvidenceWriter evidence)
    {
        return new ComponentExecutionContext(
            Variables: new Dictionary<string, object?>(),
            EvidenceWriter: evidence,
            ApprovalPolicy: ApprovalPolicy.AllowAll,
            WorkingDirectory: Environment.CurrentDirectory);
    }

    private static ComponentDefinition TestDefinition(string canonicalName, IReadOnlyList<ComponentAlias>? aliases = null)
    {
        return new ComponentDefinition(
            CanonicalName: canonicalName,
            Version: "1.0.0",
            Category: "test",
            Risk: new RiskMetadata(RiskLevel.Low),
            Dependencies: [],
            TargetRequirement: TargetRequirement.None,
            VerificationStatus: VerificationStatus.VerifiedPure,
            Schema: ComponentSchema.Empty,
            Aliases: aliases ?? [],
            Component: new NoopComponent());
    }

    private sealed class NoopComponent : IComponent
    {
        public Task<ComponentResult> ExecuteAsync(ComponentExecutionContext context, ComponentInvocation invocation, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(ComponentResult.Success());
        }
    }
}