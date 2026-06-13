using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;

namespace AutoTinyClone.Components;

public sealed record OlaModuleDescriptor(string Id, string DisplayName, string SourceName);

public sealed record OlaParameterDescriptor(
    string Name,
    string Type,
    bool Required = false,
    string Description = "",
    string ControlKind = "text");

public sealed record OlaFunctionDescriptor(
    string ModuleId,
    string ModuleName,
    string ApiName,
    string DisplayName,
    string DocumentationUrl,
    RiskLevel RiskLevel,
    bool RequiresApproval,
    bool RequiresAdmin,
    bool RequiresExpertMode,
    bool SupportsBackgroundInput,
    IReadOnlyList<OlaParameterDescriptor> Parameters,
    IReadOnlyList<string> Aliases);

public sealed class OlaFunctionCatalog
{
    private readonly Dictionary<string, OlaFunctionDescriptor> _byApiName;
    private static readonly HashSet<string> ReservedAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        "print",
        "ou-la",
        "euler-plugin",
        "欧拉",
        "截图",
        "文字识别",
        "识图",
        "识图找图",
        "image-recognition",
        "color-recognition",
        "颜色识别"
    };

    private static readonly HashSet<string> ReservedComponentNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "log",
        "start",
        "delay",
        "set-variable",
        "if",
        "else",
        "loop",
        "break",
        "continue",
        "stop-flow",
        "step-group",
        "transform-text",
        "json-query",
        "table-loop",
        "file-read",
        "file-write",
        "file-delete",
        "http-request",
        "run-process",
        "euler-window-plugin",
        "screenshot",
        "ocr",
        "find-image",
        "color-detect",
        "click",
        "keyboard-input",
        "script",
        "window",
        "find-window",
        "bind-window",
        "window-screenshot",
        "window-click",
        "mobile",
        "browser"
    };

    private OlaFunctionCatalog(IReadOnlyList<OlaModuleDescriptor> modules, IReadOnlyList<OlaFunctionDescriptor> functions)
    {
        Modules = modules;
        Functions = functions;
        _byApiName = Functions.ToDictionary(function => function.ApiName, StringComparer.OrdinalIgnoreCase);
    }

    public static OlaFunctionCatalog Default { get; } = new(
        OlaOfficialCatalogData.CreateModules(),
        Enrich(OlaOfficialCatalogData.CreateFunctions()));

    public IReadOnlyList<OlaModuleDescriptor> Modules { get; }

    public IReadOnlyList<OlaFunctionDescriptor> Functions { get; }

    public OlaFunctionDescriptor GetByApiName(string apiName)
    {
        if (_byApiName.TryGetValue(apiName, out var function))
        {
            return function;
        }

        throw new UnknownComponentException($"Unknown OLA function '{apiName}'.");
    }

    public IReadOnlyList<OlaFunctionDescriptor> Search(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Functions;
        }

        return Functions
            .Where(function =>
                function.ApiName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || function.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || function.ModuleName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || function.Aliases.Any(alias => alias.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }

    public IReadOnlyList<ComponentDefinition> CreateComponentDefinitions()
    {
        var aliasCounts = Functions
            .SelectMany(function => CreateCandidateAliases(function).Distinct(StringComparer.OrdinalIgnoreCase))
            .GroupBy(alias => alias, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);

        return Functions
            .Select(function => CreateComponentDefinition(function, aliasCounts))
            .ToArray();
    }

    private static ComponentDefinition CreateComponentDefinition(
        OlaFunctionDescriptor function,
        IReadOnlyDictionary<string, int> aliasCounts)
    {
        string canonicalName = ToComponentId(function.ApiName);
        IReadOnlyList<ComponentAlias> aliases = CreateCandidateAliases(function)
            .Where(alias => !string.Equals(alias, canonicalName, StringComparison.OrdinalIgnoreCase))
            .Where(alias => !ReservedAliases.Contains(alias))
            .Where(alias => !ReservedComponentNames.Contains(alias))
            .Where(alias => aliasCounts.TryGetValue(alias, out int count) && count == 1)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(alias => new ComponentAlias(alias))
            .ToArray();

        var schemaParameters = function.Parameters.Count > 0
            ? function.Parameters
            : [new OlaParameterDescriptor("argsJson", "object", Description: "传给官方 OLA 接口的 JSON 参数。", ControlKind: "json")];

        return new ComponentDefinition(
            canonicalName,
            "1.0.0",
            $"ola/{function.ModuleId}",
            new RiskMetadata(function.RiskLevel, $"欧拉插件 {function.ModuleName}/{function.DisplayName}。", function.RequiresApproval),
            ["OLA official DLL or COM runtime"],
            MapTarget(function),
            VerificationStatus.VerifiedRuntime,
            new ComponentSchema(schemaParameters.ToDictionary(
                parameter => parameter.Name,
                parameter => new ComponentParameter(parameter.Type, parameter.Required, parameter.Description, parameter.ControlKind),
                StringComparer.Ordinal)),
            aliases,
            new OlaComponent(function.ApiName));
    }

    private static TargetRequirement MapTarget(OlaFunctionDescriptor function)
    {
        return function.ModuleId switch
        {
            "window" or "mouse" or "keyboard" or "image-processing" or "image-recognition" or "ocr"
                or "screen-drawing" or "hotkey" or "yolo" or "video" => TargetRequirement.Desktop,
            "network" or "remote" or "messaging" => TargetRequirement.Network,
            "file" => TargetRequirement.FileSystem,
            "system" or "injection" or "memory" or "dma" or "driver-kernel" => TargetRequirement.Process,
            _ => TargetRequirement.None
        };
    }

    public static string ToComponentId(string apiName)
    {
        var builder = new System.Text.StringBuilder("ola-");
        for (var index = 0; index < apiName.Length; index++)
        {
            char character = apiName[index];
            if (!char.IsLetterOrDigit(character))
            {
                if (builder[^1] != '-')
                {
                    builder.Append('-');
                }

                continue;
            }

            if (char.IsUpper(character)
                && index > 0
                && builder[^1] != '-'
                && (char.IsLower(apiName[index - 1])
                    || char.IsDigit(apiName[index - 1])
                    || index + 1 < apiName.Length && char.IsLower(apiName[index + 1])))
            {
                builder.Append('-');
            }

            builder.Append(char.ToLowerInvariant(character));
        }

        return builder.ToString().Trim('-');
    }

    private static IEnumerable<string> CreateCandidateAliases(OlaFunctionDescriptor function)
    {
        yield return function.ApiName;
        yield return function.DisplayName;
        yield return $"欧拉:{function.DisplayName}";
        yield return $"欧拉:{function.ApiName}";

        foreach (string alias in function.Aliases)
        {
            yield return alias;
        }
    }

    private static IReadOnlyList<OlaFunctionDescriptor> Enrich(IReadOnlyList<OlaFunctionDescriptor> functions)
    {
        return functions.Select(function => function.ApiName switch
        {
            "BindWindow" => function with
            {
                RiskLevel = RiskLevel.High,
                RequiresApproval = true,
                RequiresAdmin = true,
                SupportsBackgroundInput = true,
                Parameters =
                [
                    new("hwnd", "integer", true, "目标窗口句柄。", "window"),
                    new("display", "string", true, "后台图色模式，例如 dx/gdi/vmware。", "select"),
                    new("mouse", "string", true, "后台鼠标模式。", "select"),
                    new("keyboard", "string", true, "后台键盘模式。", "select"),
                    new("mode", "integer", false, "绑定模式。", "number"),
                    new("output", "string", false, "保存绑定结果的变量名。", "variable")
                ],
                Aliases = [.. function.Aliases, "后台绑定", "绑定窗口"]
            },
            "BindWindowEx" => function with
            {
                RiskLevel = RiskLevel.High,
                RequiresApproval = true,
                RequiresAdmin = true,
                SupportsBackgroundInput = true,
                Parameters =
                [
                    new("hwnd", "integer", true, "目标窗口句柄。", "window"),
                    new("display", "string", true, "后台图色模式。", "select"),
                    new("mouse", "string", true, "后台鼠标模式。", "select"),
                    new("keyboard", "string", true, "后台键盘模式。", "select"),
                    new("public", "string", false, "公共参数。", "text"),
                    new("mode", "integer", false, "绑定模式。", "number"),
                    new("output", "string", false, "保存绑定结果的变量名。", "variable")
                ],
                Aliases = [.. function.Aliases, "高级绑定", "后台绑定高级"]
            },
            "Ocr" => function with
            {
                RiskLevel = RiskLevel.High,
                RequiresApproval = true,
                SupportsBackgroundInput = true,
                Parameters =
                [
                    new("x1", "integer", true, "识别区域左上角 X。", "number"),
                    new("y1", "integer", true, "识别区域左上角 Y。", "number"),
                    new("x2", "integer", true, "识别区域右下角 X。", "number"),
                    new("y2", "integer", true, "识别区域右下角 Y。", "number"),
                    new("colorFormat", "string", false, "颜色或过滤格式。", "text"),
                    new("similarity", "number", false, "相似度阈值。", "slider")
                ],
                Aliases = [.. function.Aliases, "文字识别", "OCR识字", "识字"]
            },
            "FindWindow" => function with
            {
                Parameters =
                [
                    new("className", "string", false, "窗口类名。"),
                    new("title", "string", false, "窗口标题。")
                ]
            },
            "FindPic" => function with
            {
                RiskLevel = RiskLevel.High,
                RequiresApproval = true,
                SupportsBackgroundInput = true,
                Parameters =
                [
                    new("x1", "integer", true, "查找区域左上角 X。", "number"),
                    new("y1", "integer", true, "查找区域左上角 Y。", "number"),
                    new("x2", "integer", true, "查找区域右下角 X。", "number"),
                    new("y2", "integer", true, "查找区域右下角 Y。", "number"),
                    new("picName", "string", true, "图片模板路径。", "file"),
                    new("deltaColor", "string", false, "偏色。"),
                    new("sim", "number", false, "相似度。", "slider")
                ],
                Aliases = [.. function.Aliases, "找图", "图像识别"]
            },
            "MoveTo" or "LeftClick" or "RightClick" or "MiddleClick" or "DoubleClick" => function with
            {
                RiskLevel = RiskLevel.High,
                RequiresApproval = true,
                SupportsBackgroundInput = true,
                Parameters =
                [
                    new("x", "integer", false, "目标 X 坐标。", "number"),
                    new("y", "integer", false, "目标 Y 坐标。", "number")
                ],
                Aliases = [.. function.Aliases, "后台鼠标"]
            },
            "KeyPress" or "KeyDown" or "KeyUp" => function with
            {
                RiskLevel = RiskLevel.High,
                RequiresApproval = true,
                SupportsBackgroundInput = true,
                Parameters = [new("keyCode", "integer", true, "虚拟键码。", "number")],
                Aliases = [.. function.Aliases, "后台键盘"]
            },
            "SendString" or "SendStringIme" => function with
            {
                RiskLevel = RiskLevel.High,
                RequiresApproval = true,
                SupportsBackgroundInput = true,
                Parameters = [new("text", "string", true, "输入文本。", "multiline")],
                Aliases = [.. function.Aliases, "后台输入"]
            },
            _ => function
        }).ToArray();
    }
}

public enum OlaRuntimeProvider
{
    Mock,
    Unavailable,
    RealCom,
    RealDll
}

public sealed record OlaRuntimeOptions(
    string? DllPath = null,
    string? ComProgId = null,
    bool EnableRealRuntime = false,
    bool UseMock = false,
    IReadOnlyList<string>? AllowedModules = null,
    bool DangerousMode = false,
    bool RequireBackgroundInput = true,
    bool RejectForegroundMouseSteal = true)
{
    public static OlaRuntimeOptions Mock { get; } = new(UseMock: true, RequireBackgroundInput: true, RejectForegroundMouseSteal: true);
}

public sealed record OlaExecutionPolicy(
    bool DangerousMode,
    IReadOnlyList<string> AllowedModules,
    bool RequireBackgroundInput,
    bool RejectForegroundMouseSteal);

public sealed record OlaSafetyDecision(bool IsAllowed, string Reason);

public sealed class OlaSafetyGate
{
    public static OlaSafetyGate Default { get; } = new();

    public OlaSafetyDecision Evaluate(OlaFunctionDescriptor function, OlaExecutionPolicy policy)
    {
        if (policy.RequireBackgroundInput && IsInputModule(function) && !function.SupportsBackgroundInput)
        {
            return new OlaSafetyDecision(false, "默认要求后台输入，但该欧拉函数未声明后台输入能力。");
        }

        if (function.RequiresExpertMode && !policy.DangerousMode)
        {
            return new OlaSafetyDecision(false, "该欧拉函数属于危险模块，需要先启用专家模式。");
        }

        if (function.RequiresExpertMode
            && policy.AllowedModules.Count > 0
            && !policy.AllowedModules.Contains(function.ModuleId, StringComparer.OrdinalIgnoreCase))
        {
            return new OlaSafetyDecision(false, $"危险模块 {function.ModuleId} 不在允许列表中。");
        }

        return new OlaSafetyDecision(true, "允许执行。");
    }

    private static bool IsInputModule(OlaFunctionDescriptor function)
    {
        return function.ModuleId is "mouse" or "keyboard"
            || function.ApiName.Contains("Click", StringComparison.OrdinalIgnoreCase)
            || function.ApiName.Contains("Key", StringComparison.OrdinalIgnoreCase)
            || function.ApiName.Contains("Input", StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record OlaTargetSession(
    string SessionId,
    long WindowHandle,
    string WindowTitle,
    string ProcessName,
    DateTimeOffset BoundAt);

public sealed record OlaCommand(
    string ModuleId,
    string ApiName,
    string DisplayName,
    IReadOnlyDictionary<string, object?> Parameters,
    OlaTargetSession? TargetSession,
    bool RequireBackgroundInput);

public static class OlaCommandBuilder
{
    public static OlaCommand Build(
        OlaFunctionDescriptor function,
        IReadOnlyDictionary<string, object?> parameters,
        OlaTargetSession? targetSession,
        bool requireBackgroundInput)
    {
        var normalized = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (OlaParameterDescriptor parameter in function.Parameters)
        {
            if (!parameters.TryGetValue(parameter.Name, out object? value))
            {
                if (parameter.Required)
                {
                    throw new ArgumentException($"欧拉函数 {function.ApiName} 缺少必填参数 {parameter.Name}。", nameof(parameters));
                }

                continue;
            }

            normalized[parameter.Name] = NormalizeValue(value, parameter.Type);
        }

        foreach ((string key, object? value) in parameters)
        {
            normalized.TryAdd(key, value);
        }

        return new OlaCommand(function.ModuleId, function.ApiName, function.DisplayName, normalized, targetSession, requireBackgroundInput);
    }

    private static object? NormalizeValue(object? value, string type)
    {
        if (value is null)
        {
            return null;
        }

        return type.ToLowerInvariant() switch
        {
            "integer" when value is int or long => Convert.ToInt64(value),
            "integer" when long.TryParse(value.ToString(), out long longValue) => longValue,
            "number" when value is decimal or double or float => Convert.ToDecimal(value),
            "number" when decimal.TryParse(value.ToString(), out decimal decimalValue) => decimalValue,
            "boolean" when value is bool => value,
            "boolean" when bool.TryParse(value.ToString(), out bool boolValue) => boolValue,
            _ => value
        };
    }
}

public sealed record OlaRuntimeHealth(
    OlaRuntimeProvider Provider,
    bool IsReady,
    string Message,
    string? RuntimePath = null);

public sealed record OlaInvocationResult(
    bool IsSuccess,
    OlaRuntimeProvider Provider,
    string Message,
    string RawResult,
    JsonElement? ParsedResult,
    bool CursorMoved,
    bool ForegroundChanged);

public interface IOlaRuntime
{
    OlaRuntimeHealth GetHealth();

    Task<OlaInvocationResult> InvokeAsync(OlaCommand command, CancellationToken cancellationToken = default);
}

public sealed class MockOlaRuntime : IOlaRuntime
{
    private readonly List<OlaCommand> _invocations = [];

    public IReadOnlyList<OlaCommand> Invocations => _invocations;

    public OlaRuntimeHealth GetHealth()
    {
        return new OlaRuntimeHealth(OlaRuntimeProvider.Mock, true, "Mock OLA 运行时已启用。");
    }

    public Task<OlaInvocationResult> InvokeAsync(OlaCommand command, CancellationToken cancellationToken = default)
    {
        _invocations.Add(command);
        JsonElement parsed = JsonSerializer.SerializeToElement(new
        {
            ok = true,
            provider = "Mock",
            command.ApiName,
            command.Parameters
        });

        return Task.FromResult(new OlaInvocationResult(
            true,
            OlaRuntimeProvider.Mock,
            $"Mock 已执行欧拉函数 {command.ApiName}。",
            parsed.GetRawText(),
            parsed,
            CursorMoved: false,
            ForegroundChanged: false));
    }
}

public sealed class UnavailableOlaRuntime : IOlaRuntime
{
    private readonly string _reason;

    public UnavailableOlaRuntime(string reason)
    {
        _reason = reason;
    }

    public OlaRuntimeHealth GetHealth()
    {
        return new OlaRuntimeHealth(OlaRuntimeProvider.Unavailable, false, _reason);
    }

    public Task<OlaInvocationResult> InvokeAsync(OlaCommand command, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new OlaInvocationResult(
            false,
            OlaRuntimeProvider.Unavailable,
            $"{_reason}，无法执行欧拉函数 {command.ApiName}。",
            string.Empty,
            null,
            CursorMoved: false,
            ForegroundChanged: false));
    }
}

public sealed class OlaComRuntime : IOlaRuntime
{
    private readonly OlaRuntimeOptions _options;

    public OlaComRuntime(OlaRuntimeOptions options)
    {
        _options = options;
    }

    public OlaRuntimeHealth GetHealth()
    {
        if (string.IsNullOrWhiteSpace(_options.ComProgId))
        {
            return new OlaRuntimeHealth(OlaRuntimeProvider.RealCom, false, "未配置 OLA COM ProgID。");
        }

        if (!OperatingSystem.IsWindows())
        {
            return new OlaRuntimeHealth(OlaRuntimeProvider.RealCom, false, "OLA COM 运行时只支持 Windows。");
        }

        return GetHealthWindows();
    }

    [SupportedOSPlatform("windows")]
    private OlaRuntimeHealth GetHealthWindows()
    {
        string progId = _options.ComProgId ?? string.Empty;
        Type? type = Type.GetTypeFromProgID(progId, throwOnError: false);
        return type is null
            ? new OlaRuntimeHealth(OlaRuntimeProvider.RealCom, false, $"未找到 OLA COM：{progId}。")
            : new OlaRuntimeHealth(OlaRuntimeProvider.RealCom, true, $"已找到 OLA COM：{progId}。");
    }

    public Task<OlaInvocationResult> InvokeAsync(OlaCommand command, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ComProgId))
        {
            return Task.FromResult(Failed(command, "未配置 OLA COM ProgID。"));
        }

        if (!OperatingSystem.IsWindows())
        {
            return Task.FromResult(Failed(command, "OLA COM 运行时只支持 Windows。"));
        }

        return InvokeWindowsAsync(command);
    }

    [SupportedOSPlatform("windows")]
    private Task<OlaInvocationResult> InvokeWindowsAsync(OlaCommand command)
    {
        string progId = _options.ComProgId ?? string.Empty;
        Type? type = Type.GetTypeFromProgID(progId, throwOnError: false);
        if (type is null)
        {
            return Task.FromResult(Failed(command, $"未找到 OLA COM：{progId}。"));
        }

        object? instance = null;
        try
        {
            instance = Activator.CreateInstance(type);
            object?[] args = command.Parameters.Values.ToArray();
            object? raw = type.InvokeMember(command.ApiName, BindingFlags.InvokeMethod, binder: null, target: instance, args: args);
            string rawText = raw?.ToString() ?? string.Empty;
            return Task.FromResult(new OlaInvocationResult(
                true,
                OlaRuntimeProvider.RealCom,
                $"已通过 COM 调用欧拉函数 {command.ApiName}。",
                rawText,
                TryParseJson(rawText),
                CursorMoved: false,
                ForegroundChanged: false));
        }
        catch (Exception exception) when (exception is COMException or TargetInvocationException or MissingMethodException or ArgumentException)
        {
            return Task.FromResult(Failed(command, $"COM 调用欧拉函数 {command.ApiName} 失败：{exception.Message}"));
        }
        finally
        {
            if (instance is not null && Marshal.IsComObject(instance))
            {
                Marshal.FinalReleaseComObject(instance);
            }
        }
    }

    private static OlaInvocationResult Failed(OlaCommand command, string message)
    {
        return new OlaInvocationResult(false, OlaRuntimeProvider.RealCom, message, string.Empty, null, false, false);
    }

    private static JsonElement? TryParseJson(string rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(rawText);
            return JsonSerializer.SerializeToElement(document.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public sealed class OlaDllRuntime : IOlaRuntime, IDisposable
{
    private readonly OlaRuntimeOptions _options;
    private IntPtr _library;

    public OlaDllRuntime(OlaRuntimeOptions options)
    {
        _options = options;
    }

    public OlaRuntimeHealth GetHealth()
    {
        if (string.IsNullOrWhiteSpace(_options.DllPath))
        {
            return new OlaRuntimeHealth(OlaRuntimeProvider.RealDll, false, "未配置欧拉 DLL 路径。");
        }

        if (!File.Exists(_options.DllPath))
        {
            return new OlaRuntimeHealth(OlaRuntimeProvider.RealDll, false, $"未找到欧拉 DLL：{_options.DllPath}。", _options.DllPath);
        }

        return TryLoad(out string message)
            ? new OlaRuntimeHealth(OlaRuntimeProvider.RealDll, true, message, _options.DllPath)
            : new OlaRuntimeHealth(OlaRuntimeProvider.RealDll, false, message, _options.DllPath);
    }

    public Task<OlaInvocationResult> InvokeAsync(OlaCommand command, CancellationToken cancellationToken = default)
    {
        OlaRuntimeHealth health = GetHealth();
        if (!health.IsReady)
        {
            return Task.FromResult(new OlaInvocationResult(false, OlaRuntimeProvider.RealDll, health.Message, string.Empty, null, false, false));
        }

        if (!NativeLibrary.TryGetExport(_library, command.ApiName, out _))
        {
            return Task.FromResult(new OlaInvocationResult(
                false,
                OlaRuntimeProvider.RealDll,
                $"欧拉 DLL 已加载，但未找到导出函数 {command.ApiName}；请确认官方 DLL 版本或改用 COM 免注册接口。",
                string.Empty,
                null,
                false,
                false));
        }

        return Task.FromResult(new OlaInvocationResult(
            false,
            OlaRuntimeProvider.RealDll,
            $"已找到导出函数 {command.ApiName}，但 DLL 直接调用需要该函数的精确官方签名；为避免错误调用，当前仅在 COM 模式执行泛化调用。",
            string.Empty,
            null,
            false,
            false));
    }

    public void Dispose()
    {
        if (_library != IntPtr.Zero)
        {
            NativeLibrary.Free(_library);
            _library = IntPtr.Zero;
        }
    }

    private bool TryLoad(out string message)
    {
        if (_library != IntPtr.Zero)
        {
            message = $"欧拉 DLL 已加载：{_options.DllPath}。";
            return true;
        }

        try
        {
            _library = NativeLibrary.Load(_options.DllPath!);
            message = $"欧拉 DLL 已加载：{_options.DllPath}。";
            return true;
        }
        catch (Exception exception) when (exception is DllNotFoundException or BadImageFormatException or IOException)
        {
            message = $"欧拉 DLL 加载失败：{exception.Message}";
            return false;
        }
    }
}

public static class OlaRuntimeFactory
{
    public static IOlaRuntime Create(OlaRuntimeOptions options)
    {
        if (options.UseMock)
        {
            return new MockOlaRuntime();
        }

        if (!options.EnableRealRuntime)
        {
            return new UnavailableOlaRuntime("未配置官方欧拉 DLL/COM");
        }

        if (!string.IsNullOrWhiteSpace(options.ComProgId))
        {
            return new OlaComRuntime(options);
        }

        if (!string.IsNullOrWhiteSpace(options.DllPath))
        {
            return new OlaDllRuntime(options);
        }

        return new UnavailableOlaRuntime("已启用真实欧拉，但没有配置 DLL 路径或 COM ProgID");
    }
}

internal sealed class OlaComponent : IComponent
{
    private readonly string _apiName;

    public OlaComponent(string apiName)
    {
        _apiName = apiName;
    }

    public async Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        OlaFunctionDescriptor function = OlaFunctionCatalog.Default.GetByApiName(_apiName);
        OlaExecutionPolicy policy = context.OlaPolicy ?? new OlaExecutionPolicy(
            DangerousMode: false,
            AllowedModules: [],
            RequireBackgroundInput: true,
            RejectForegroundMouseSteal: true);
        OlaSafetyDecision decision = OlaSafetyGate.Default.Evaluate(function, policy);
        if (!decision.IsAllowed)
        {
            return ComponentResult.Failed(decision.Reason);
        }

        IReadOnlyDictionary<string, object?> parameters = invocation.Parameters ?? new Dictionary<string, object?>();
        OlaTargetSession? session = CreateTargetSession(parameters);
        OlaCommand command = OlaCommandBuilder.Build(function, parameters, session, policy.RequireBackgroundInput);
        IOlaRuntime runtime = context.OlaRuntime ?? new UnavailableOlaRuntime("未配置官方欧拉 DLL/COM");
        OlaInvocationResult result = await runtime.InvokeAsync(command, cancellationToken);

        JsonElement evidence = JsonSerializer.SerializeToElement(new
        {
            provider = result.Provider.ToString(),
            result.IsSuccess,
            result.Message,
            command.ApiName,
            command.ModuleId,
            command.RequireBackgroundInput,
            cursorMoved = result.CursorMoved,
            foregroundChanged = result.ForegroundChanged,
            command.Parameters,
            result.RawResult
        });
        await context.EvidenceWriter.WriteAsync(
            $"ola/{Guid.NewGuid():N}-{command.ApiName}.json",
            evidence.GetRawText(),
            "ola.invocation",
            result.Message,
            cancellationToken);

        return result.IsSuccess
            ? ComponentResult.Success(result.Message)
            : ComponentResult.Failed(result.Message);
    }

    private static OlaTargetSession? CreateTargetSession(IReadOnlyDictionary<string, object?> parameters)
    {
        if (!parameters.TryGetValue("hwnd", out object? hwndRaw)
            && !parameters.TryGetValue("windowHandle", out hwndRaw))
        {
            return null;
        }

        if (!long.TryParse(hwndRaw?.ToString(), out long hwnd))
        {
            return null;
        }

        string title = parameters.TryGetValue("windowTitle", out object? titleRaw)
            ? titleRaw?.ToString() ?? string.Empty
            : string.Empty;
        string process = parameters.TryGetValue("processName", out object? processRaw)
            ? processRaw?.ToString() ?? string.Empty
            : string.Empty;

        return new OlaTargetSession($"hwnd-{hwnd}", hwnd, title, process, DateTimeOffset.UtcNow);
    }
}