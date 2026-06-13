using AutoTinyClone.Components;

namespace AutoTinyClone.Components.Tests;

public sealed class OlaIntegrationContractTests
{
    [Fact]
    public void OfficialOlaCatalogCoversModulesAndFunctionsFromPublicDocs()
    {
        var catalog = OlaFunctionCatalog.Default;

        Assert.True(catalog.Functions.Count >= 850);
        Assert.Contains(catalog.Modules, module => module.Id == "authorization" && module.DisplayName == "授权管理");
        Assert.Contains(catalog.Modules, module => module.Id == "window" && module.DisplayName == "窗口");
        Assert.Contains(catalog.Modules, module => module.Id == "ocr" && module.DisplayName == "OCR");
        Assert.Contains(catalog.Modules, module => module.Id == "yolo" && module.DisplayName == "YOLO");
        Assert.Contains(catalog.Modules, module => module.Id == "driver-kernel" && module.DisplayName == "驱动内核");
        Assert.Contains(catalog.Modules, module => module.Id == "dma" && module.DisplayName == "DMA");
        Assert.Contains(catalog.Modules, module => module.Id == "system" && module.DisplayName == "系统");

        var bindWindow = catalog.GetByApiName("BindWindow");
        Assert.Equal("绑定窗口", bindWindow.DisplayName);
        Assert.Equal("window", bindWindow.ModuleId);
        Assert.True(bindWindow.SupportsBackgroundInput);
        Assert.True(bindWindow.RequiresAdmin);
        Assert.Equal(RiskLevel.High, bindWindow.RiskLevel);
        Assert.Contains(bindWindow.Parameters, parameter => parameter.Name == "hwnd");
        Assert.Contains(bindWindow.Parameters, parameter => parameter.Name == "display");
        Assert.Contains(bindWindow.Parameters, parameter => parameter.Name == "mouse");
        Assert.Contains(bindWindow.Parameters, parameter => parameter.Name == "keyboard");

        var inject = catalog.GetByApiName("Inject");
        Assert.Equal(RiskLevel.Critical, inject.RiskLevel);
        Assert.True(inject.RequiresExpertMode);
        Assert.True(inject.RequiresApproval);

        var ocr = catalog.GetByApiName("Ocr");
        Assert.Equal("ocr", ocr.ModuleId);
        Assert.Contains(ocr.Aliases, alias => alias.Contains("文字识别", StringComparison.Ordinal));
    }

    [Fact]
    public void OlaFunctionsAreExposedAsRunnableComponents()
    {
        var registry = BuiltInComponentRegistry.Default;

        var bindWindow = registry.Resolve("ola-bind-window").Definition;
        Assert.Equal("ola-bind-window", bindWindow.CanonicalName);
        Assert.Equal("ola/window", bindWindow.Category);
        Assert.Equal(VerificationStatus.VerifiedRuntime, bindWindow.VerificationStatus);
        Assert.True(bindWindow.Schema.Parameters.ContainsKey("hwnd"));
        Assert.True(bindWindow.Schema.Parameters.ContainsKey("display"));
        Assert.Contains(bindWindow.Aliases, alias => alias.Name == "BindWindow");
        Assert.Contains(bindWindow.Aliases, alias => alias.Name == "绑定窗口");

        var inject = registry.Resolve("ola-inject").Definition;
        Assert.Equal(RiskLevel.Critical, inject.Risk.Level);
        Assert.True(inject.Risk.RequiresApproval);
        Assert.Equal(TargetRequirement.Process, inject.TargetRequirement);

        Assert.True(registry.Definitions.Count(definition => definition.CanonicalName.StartsWith("ola-", StringComparison.Ordinal)) >= 850);
    }

    [Fact]
    public void OlaCommandBuilderPreservesTypedParametersAndBackgroundPolicy()
    {
        var function = OlaFunctionCatalog.Default.GetByApiName("BindWindow");
        var command = OlaCommandBuilder.Build(
            function,
            new Dictionary<string, object?>
            {
                ["hwnd"] = 12345,
                ["display"] = "dx",
                ["mouse"] = "dx.mouse.position.lock.api",
                ["keyboard"] = "dx.keypad.input.lock.api"
            },
            new OlaTargetSession("session-1", 12345, "记事本", "notepad", DateTimeOffset.UtcNow),
            requireBackgroundInput: true);

        Assert.Equal("BindWindow", command.ApiName);
        Assert.Equal("window", command.ModuleId);
        Assert.True(command.RequireBackgroundInput);
        Assert.Equal(12345L, command.TargetSession?.WindowHandle);
        Assert.Equal("dx", command.Parameters["display"]);
        Assert.Equal("dx.mouse.position.lock.api", command.Parameters["mouse"]);
        Assert.Equal("dx.keypad.input.lock.api", command.Parameters["keyboard"]);
    }

    [Fact]
    public async Task MockRuntimeExecutesAndRecordsOlaInvocationEvidence()
    {
        var function = OlaFunctionCatalog.Default.GetByApiName("Ocr");
        var command = OlaCommandBuilder.Build(
            function,
            new Dictionary<string, object?> { ["x1"] = 0, ["y1"] = 0, ["x2"] = 100, ["y2"] = 30 },
            targetSession: null,
            requireBackgroundInput: true);
        var runtime = new MockOlaRuntime();

        var result = await runtime.InvokeAsync(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(OlaRuntimeProvider.Mock, result.Provider);
        Assert.Equal("Ocr", Assert.Single(runtime.Invocations).ApiName);
        Assert.False(result.CursorMoved);
        Assert.False(result.ForegroundChanged);
    }

    [Fact]
    public async Task UnavailableRuntimeFailsWithoutPretendingRealExecution()
    {
        var runtime = new UnavailableOlaRuntime("未配置官方欧拉 DLL/COM");
        var command = OlaCommandBuilder.Build(
            OlaFunctionCatalog.Default.GetByApiName("GetPlugInfo"),
            new Dictionary<string, object?>(),
            targetSession: null,
            requireBackgroundInput: false);

        var health = runtime.GetHealth();
        var result = await runtime.InvokeAsync(command, CancellationToken.None);

        Assert.Equal(OlaRuntimeProvider.Unavailable, health.Provider);
        Assert.False(health.IsReady);
        Assert.False(result.IsSuccess);
        Assert.Equal(OlaRuntimeProvider.Unavailable, result.Provider);
        Assert.Contains("未配置", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DangerousOlaFunctionsAreDeniedUnlessExpertModeAndAllowlistAgree()
    {
        var inject = OlaFunctionCatalog.Default.GetByApiName("Inject");
        var defaultPolicy = new OlaExecutionPolicy(
            DangerousMode: false,
            AllowedModules: [],
            RequireBackgroundInput: true,
            RejectForegroundMouseSteal: true);

        var denied = OlaSafetyGate.Default.Evaluate(inject, defaultPolicy);
        Assert.False(denied.IsAllowed);
        Assert.Contains("专家模式", denied.Reason, StringComparison.Ordinal);

        var allowedPolicy = defaultPolicy with
        {
            DangerousMode = true,
            AllowedModules = ["injection"]
        };
        var allowed = OlaSafetyGate.Default.Evaluate(inject, allowedPolicy);
        Assert.True(allowed.IsAllowed);
    }

    [Fact]
    public void RuntimeFactoryDistinguishesMockUnavailableComAndDllConfigurations()
    {
        Assert.IsType<MockOlaRuntime>(OlaRuntimeFactory.Create(OlaRuntimeOptions.Mock));

        var unavailable = OlaRuntimeFactory.Create(new OlaRuntimeOptions(EnableRealRuntime: false));
        Assert.Equal(OlaRuntimeProvider.Unavailable, unavailable.GetHealth().Provider);

        var com = OlaRuntimeFactory.Create(new OlaRuntimeOptions(EnableRealRuntime: true, ComProgId: "OlaPlug.DoesNotExist"));
        Assert.Equal(OlaRuntimeProvider.RealCom, com.GetHealth().Provider);

        var dll = OlaRuntimeFactory.Create(new OlaRuntimeOptions(EnableRealRuntime: true, DllPath: @"C:\missing\OLAPlug.dll"));
        Assert.Equal(OlaRuntimeProvider.RealDll, dll.GetHealth().Provider);
    }
}