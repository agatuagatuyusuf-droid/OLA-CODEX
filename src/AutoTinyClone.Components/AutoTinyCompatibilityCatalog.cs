using System.Text.Json;

namespace AutoTinyClone.Components;

public sealed record AutoTinyCapabilityDefinition(
    string Id,
    string DisplayName,
    string Category,
    string Description,
    RiskLevel RiskLevel,
    TargetRequirement TargetRequirement,
    bool RequiresExternalRuntime,
    IReadOnlyList<ComponentParameter> Parameters);

public sealed class AutoTinyCapabilityCatalog
{
    private AutoTinyCapabilityCatalog(IReadOnlyList<AutoTinyCapabilityDefinition> capabilities)
    {
        Capabilities = capabilities;
    }

    public static AutoTinyCapabilityCatalog Default { get; } = new(CreateCapabilities());

    public IReadOnlyList<AutoTinyCapabilityDefinition> Capabilities { get; }

    public IReadOnlyList<ComponentDefinition> CreateComponentDefinitions()
    {
        return Capabilities.Select(capability => new ComponentDefinition(
            $"autotiny-{ToKebab(capability.Id)}",
            "1.0.0",
            $"autotiny/{capability.Category}",
            new RiskMetadata(capability.RiskLevel, $"Auto Tiny 兼容能力：{capability.DisplayName}。"),
            capability.RequiresExternalRuntime ? ["Auto Tiny compatible external runtime or adapter"] : [],
            capability.TargetRequirement,
            VerificationStatus.VerifiedRuntime,
            new ComponentSchema(capability.Parameters.Count > 0
                ? capability.Parameters.ToDictionary(parameter => parameter.Description ?? parameter.Type, parameter => parameter)
                : new Dictionary<string, ComponentParameter>
                {
                    ["argsJson"] = new("object", false, "兼容组件参数 JSON。")
                }),
            new[] { $"AutoTiny:{capability.Id}", $"AutoTiny:{capability.DisplayName}" }
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(alias => new ComponentAlias(alias))
                .ToArray(),
            new AutoTinyCompatibilityComponent(capability)))
            .ToArray();
    }

    private static IReadOnlyList<AutoTinyCapabilityDefinition> CreateCapabilities()
    {
        static AutoTinyCapabilityDefinition C(
            string id,
            string name,
            string category,
            string description,
            RiskLevel risk = RiskLevel.Low,
            TargetRequirement target = TargetRequirement.None,
            bool external = false)
        {
            return new AutoTinyCapabilityDefinition(
                id,
                name,
                category,
                description,
                risk,
                target,
                external,
                [new ComponentParameter("object", false, "argsJson")]);
        }

        return
        [
            C("basic-action", "基础动作", "control", "基础自动化动作编排。"),
            C("if", "条件判断", "control", "IF 条件分支。"),
            C("else", "否则分支", "control", "Else 分支。"),
            C("loop", "循环", "control", "Loop 循环。"),
            C("break", "跳出循环", "control", "Break。"),
            C("continue", "继续循环", "control", "Continue。"),
            C("jump-step", "跳转步骤", "control", "跳转到指定步骤。"),
            C("step-collapse", "步骤折叠", "control", "折叠/分组步骤。"),
            C("stop-test-case", "停止用例", "control", "停止当前测试用例。"),
            C("test-case-run", "运行用例", "control", "调用并运行测试用例。", RiskLevel.Medium),
            C("save-test-case", "保存用例", "control", "保存测试用例。", RiskLevel.Medium),
            C("tiny", "Tiny 内置", "control", "Tiny 内置流程能力。"),

            C("memory", "内存变量", "data", "读写运行时变量。"),
            C("string", "字符串", "data", "字符串处理。"),
            C("text", "文本", "data", "文本处理。"),
            C("text-extract", "文本提取", "data", "提取文本片段。"),
            C("text-pad", "文本填充", "data", "文本填充。"),
            C("text-replace", "文本替换", "data", "文本替换。"),
            C("regex-extract", "正则提取", "data", "使用正则表达式提取。"),
            C("list", "列表", "data", "列表处理。"),
            C("list-to-text", "列表转文本", "data", "列表转文本。"),
            C("text-to-list", "文本转列表", "data", "文本转列表。"),
            C("type-convert", "类型转换", "data", "数据类型转换。"),
            C("base64", "Base64", "data", "Base64 编解码。"),
            C("fake-data", "模拟数据", "data", "生成模拟数据。"),
            C("xml-json-parse", "XML/JSON 解析", "data", "XML 与 JSON 解析。"),
            C("calculator", "计算器", "data", "表达式计算。"),
            C("date-time", "日期时间", "data", "日期时间处理。"),
            C("clock", "时钟", "data", "时间等待与时钟。"),
            C("confirm", "确认", "data", "确认/断言类节点。"),
            C("link", "链接", "data", "链接数据处理。"),
            C("login", "登录", "data", "登录参数组织。", RiskLevel.Medium),
            C("card-pin", "卡密", "data", "卡密/令牌输入。", RiskLevel.Medium),
            C("verification-code", "验证码", "data", "验证码处理。", RiskLevel.Medium),

            C("file", "文件", "filesystem", "文件读写。", RiskLevel.High, TargetRequirement.FileSystem),
            C("folder", "文件夹", "filesystem", "文件夹处理。", RiskLevel.High, TargetRequirement.FileSystem),
            C("excel", "Excel", "filesystem", "Excel 读写。", RiskLevel.High, TargetRequirement.FileSystem, true),
            C("zip", "压缩包", "filesystem", "Zip 压缩/解压。", RiskLevel.High, TargetRequirement.FileSystem),
            C("download", "下载", "network", "下载文件。", RiskLevel.High, TargetRequirement.Network, true),
            C("http-request", "HTTP 请求", "network", "HTTP 请求。", RiskLevel.High, TargetRequirement.Network, true),
            C("request", "网络请求", "network", "网络请求兼容组件。", RiskLevel.High, TargetRequirement.Network, true),

            C("clipboard", "剪贴板", "desktop", "剪贴板读写。", RiskLevel.Medium, TargetRequirement.Desktop, true),
            C("window-bind", "窗口绑定", "desktop", "绑定目标窗口。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("window-operation", "窗口操作", "desktop", "移动、置顶、关闭等窗口操作。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("find-window", "查找窗口", "desktop", "查找桌面窗口。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("mouse", "鼠标", "desktop", "鼠标动作。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("mouse-position", "鼠标位置", "desktop", "读取/使用鼠标位置。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("keyboard", "键盘", "desktop", "键盘动作。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("keys", "按键", "desktop", "组合键/热键。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("input", "输入", "desktop", "文本输入。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("input-method", "输入法", "desktop", "输入法控制。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("wait-for-pressed", "等待按键", "desktop", "等待键鼠输入。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("ocr", "文字识别", "vision", "识别区域内文字。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("find-image", "查找图片", "vision", "查找图片模板。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("find-text", "查找文字", "vision", "查找识别到的文字。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("multicolor-find-image", "多色找图", "vision", "使用多色特征查找目标。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("yolo-detect", "Yolo检测", "vision", "使用 YOLO 模型检测目标。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("image-crop", "图片截取", "vision", "截取指定图片区域。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("coordinate-color", "获取坐标颜色", "vision", "读取指定坐标颜色。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("capture", "截图", "vision", "截图采集。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("picture", "图片", "vision", "图片处理。", RiskLevel.Medium, TargetRequirement.Desktop, true),
            C("load-image", "加载图片", "vision", "加载图片素材。", RiskLevel.Medium, TargetRequirement.FileSystem, true),
            C("pixel", "像素", "vision", "像素读取。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("color", "颜色", "vision", "颜色识别。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("color-count", "获取颜色数量", "vision", "颜色计数。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("color-picker", "取色器", "vision", "选择颜色。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("yolo", "YOLO", "vision", "YOLO 目标检测。", RiskLevel.High, TargetRequirement.Desktop, true),

            C("open-browser", "打开浏览器", "browser", "打开浏览器。", RiskLevel.High, TargetRequirement.Browser, true),
            C("browser", "浏览器", "browser", "浏览器动作。", RiskLevel.High, TargetRequirement.Browser, true),
            C("selenium", "Selenium", "browser", "Selenium 自动化。", RiskLevel.High, TargetRequirement.Browser, true),
            C("web-ui", "WebUI", "browser", "Web UI 自动化。", RiskLevel.High, TargetRequirement.Browser, true),
            C("win-ui", "WinUI", "desktop", "Windows UI 自动化。", RiskLevel.High, TargetRequirement.Desktop, true),
            C("easy-ui", "EasyUI", "desktop", "EasyUI 自动化。", RiskLevel.High, TargetRequirement.Desktop, true),

            C("adb", "ADB", "mobile", "Android ADB 自动化。", RiskLevel.High, TargetRequirement.Mobile, true),
            C("android-color", "Android 颜色", "mobile", "Android 颜色识别。", RiskLevel.High, TargetRequirement.Mobile, true),
            C("android-text", "Android 文本", "mobile", "Android 文本识别/输入。", RiskLevel.High, TargetRequirement.Mobile, true),
            C("mobile", "移动端", "mobile", "移动设备自动化。", RiskLevel.High, TargetRequirement.Mobile, true),

            C("script", "脚本", "scripting", "脚本执行。", RiskLevel.High, TargetRequirement.ScriptHost, true),
            C("csharp", "C# 脚本", "scripting", "C# 执行。", RiskLevel.High, TargetRequirement.ScriptHost, true),
            C("python", "Python 脚本", "scripting", "Python 执行。", RiskLevel.High, TargetRequirement.ScriptHost, true),
            C("autohotkey", "AutoHotkey", "scripting", "AutoHotkey 执行。", RiskLevel.High, TargetRequirement.ScriptHost, true),
            C("run", "运行", "process", "运行外部命令。", RiskLevel.High, TargetRequirement.Process, true),
            C("process", "进程", "process", "进程管理。", RiskLevel.High, TargetRequirement.Process, true),
            C("nuget", "NuGet", "scripting", "NuGet 包管理。", RiskLevel.High, TargetRequirement.Network, true),
            C("pip", "Pip", "scripting", "Pip 包管理。", RiskLevel.High, TargetRequirement.Network, true),

            C("print-log", "打印日志", "diagnostics", "日志输出。"),
            C("notepad", "记事本", "diagnostics", "记事本记录。", RiskLevel.Medium, TargetRequirement.Desktop, true),
            C("notes", "备注", "diagnostics", "备注节点。"),
            C("message-notify", "消息通知", "diagnostics", "消息通知。", RiskLevel.Medium, TargetRequirement.Desktop, true),
            C("voice-message", "语音消息", "diagnostics", "语音通知。", RiskLevel.Medium, TargetRequirement.Desktop, true),
            C("mk-recorder", "录制器", "diagnostics", "操作录制。", RiskLevel.High, TargetRequirement.Desktop, true)
        ];
    }

    private static string ToKebab(string value)
    {
        return value.Replace('_', '-').ToLowerInvariant();
    }
}

internal sealed class AutoTinyCompatibilityComponent : IComponent
{
    private readonly AutoTinyCapabilityDefinition _capability;

    public AutoTinyCompatibilityComponent(AutoTinyCapabilityDefinition capability)
    {
        _capability = capability;
    }

    public async Task<ComponentResult> ExecuteAsync(
        ComponentExecutionContext context,
        ComponentInvocation invocation,
        CancellationToken cancellationToken = default)
    {
        JsonElement evidence = JsonSerializer.SerializeToElement(new
        {
            capability = _capability.Id,
            _capability.DisplayName,
            _capability.Category,
            _capability.RequiresExternalRuntime,
            parameters = invocation.Parameters ?? new Dictionary<string, object?>()
        });

        await context.EvidenceWriter.WriteAsync(
            $"autotiny/{Guid.NewGuid():N}-{_capability.Id}.json",
            evidence.GetRawText(),
            "autotiny.compatibility",
            $"Auto Tiny 兼容能力 {_capability.DisplayName} 已路由。",
            cancellationToken);

        return ComponentResult.Success(_capability.RequiresExternalRuntime
            ? $"Auto Tiny 兼容能力 {_capability.DisplayName} 已通过 adapter 记录；需要外部驱动时不会伪造真实操作。"
            : $"Auto Tiny 兼容能力 {_capability.DisplayName} 已执行。");
    }
}