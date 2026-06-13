using System.Collections.ObjectModel;

using AutoTinyClone.Components;

namespace AutoTinyClone.Desktop.ViewModels;

public sealed class ComponentLibraryViewModel : ObservableObject
{
    private static readonly string[] CommonVisionComponentIds =
    [
        "autotiny-ocr",
        "autotiny-find-image",
        "autotiny-find-text",
        "autotiny-multicolor-find-image",
        "autotiny-verification-code",
        "autotiny-yolo-detect",
        "autotiny-image-crop",
        "autotiny-load-image",
        "autotiny-coordinate-color",
        "autotiny-color-count"
    ];

    private ComponentTemplateViewModel? _selectedComponent;
    private string _selectedCategory = "常用视觉";
    private string _searchText = string.Empty;

    public ComponentLibraryViewModel()
    {
        foreach (ComponentDefinition definition in BuiltInComponentRegistry.Default.Definitions
            .OrderBy(definition => definition.Risk.Level)
            .ThenBy(definition => definition.Category, StringComparer.Ordinal)
            .ThenBy(definition => definition.CanonicalName, StringComparer.Ordinal))
        {
            Components.Add(ComponentTemplateViewModel.FromDefinition(definition));
        }

        Categories.Add("全部");
        Categories.Add("常用视觉");
        foreach (string category in Components
            .Select(component => component.Category)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(category => category, StringComparer.Ordinal))
        {
            Categories.Add(category);
        }

        if (!Categories.Contains(SelectedCategory))
        {
            SelectedCategory = "全部";
        }

        SelectedComponent = Components.FirstOrDefault(component => component.DisplayName == "查找图片")
            ?? Components.FirstOrDefault();
        ApplyFilter();
    }

    public ObservableCollection<ComponentTemplateViewModel> Components { get; } = [];

    public ObservableCollection<ComponentTemplateViewModel> FilteredComponents { get; } = [];

    public ObservableCollection<string> Categories { get; } = [];

    public ComponentTemplateViewModel? SelectedComponent
    {
        get => _selectedComponent;
        set => SetProperty(ref _selectedComponent, value);
    }

    public string SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            if (SetProperty(ref _selectedCategory, string.IsNullOrWhiteSpace(value) ? "全部" : value))
            {
                ApplyFilter();
            }
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                ApplyFilter();
            }
        }
    }

    private void ApplyFilter()
    {
        string query = SearchText.Trim();
        FilteredComponents.Clear();
        foreach (ComponentTemplateViewModel component in GetFilteredComponents(query))
        {
            FilteredComponents.Add(component);
        }

        if (SelectedComponent is null || !FilteredComponents.Contains(SelectedComponent))
        {
            SelectedComponent = FilteredComponents.FirstOrDefault();
        }
    }

    private bool MatchesCategory(ComponentTemplateViewModel component)
    {
        return !string.IsNullOrWhiteSpace(SearchText)
            || string.Equals(SelectedCategory, "全部", StringComparison.Ordinal)
            || string.Equals(SelectedCategory, "常用视觉", StringComparison.Ordinal)
                && CommonVisionComponentIds.Contains(component.ComponentId, StringComparer.OrdinalIgnoreCase)
            || string.Equals(component.Category, SelectedCategory, StringComparison.Ordinal);
    }

    private IEnumerable<ComponentTemplateViewModel> GetFilteredComponents(string query)
    {
        IEnumerable<ComponentTemplateViewModel> matches = Components
            .Where(component => MatchesCategory(component) && Matches(component, query));

        if (!string.IsNullOrWhiteSpace(query) || !string.Equals(SelectedCategory, "常用视觉", StringComparison.Ordinal))
        {
            return matches;
        }

        var order = CommonVisionComponentIds
            .Select((componentId, index) => (componentId, index))
            .ToDictionary(item => item.componentId, item => item.index, StringComparer.OrdinalIgnoreCase);
        return matches.OrderBy(component => order.TryGetValue(component.ComponentId, out int index) ? index : int.MaxValue);
    }

    private static bool Matches(ComponentTemplateViewModel component, string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        return component.ComponentId.Contains(query, StringComparison.OrdinalIgnoreCase)
            || component.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
            || component.Category.Contains(query, StringComparison.OrdinalIgnoreCase)
            || component.RiskDisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
            || component.VerificationDisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
            || component.SearchText.Contains(query, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class ComponentTemplateViewModel
{
    private static readonly IReadOnlyDictionary<string, OlaFunctionDescriptor> OlaFunctionsByComponentId =
        OlaFunctionCatalog.Default.Functions.ToDictionary(
            function => OlaFunctionCatalog.ToComponentId(function.ApiName),
            StringComparer.OrdinalIgnoreCase);

    private static readonly IReadOnlyDictionary<string, OlaModuleDescriptor> OlaModulesById =
        OlaFunctionCatalog.Default.Modules.ToDictionary(module => module.Id, StringComparer.OrdinalIgnoreCase);

    private static readonly IReadOnlyDictionary<string, AutoTinyCapabilityDefinition> AutoTinyCapabilitiesByComponentId =
        AutoTinyCapabilityCatalog.Default.Capabilities.ToDictionary(
            capability => $"autotiny-{capability.Id}",
            StringComparer.OrdinalIgnoreCase);

    private ComponentTemplateViewModel(
        string componentId,
        string displayName,
        string category,
        string riskLevel,
        string verification,
        string searchText,
        IReadOnlyDictionary<string, string> defaultParameters)
    {
        ComponentId = componentId;
        DisplayName = displayName;
        Category = category;
        RiskLevel = riskLevel;
        Verification = verification;
        SearchText = searchText;
        DefaultParameters = defaultParameters;
    }

    public string ComponentId { get; }

    public string DisplayName { get; }

    public string DisplaySubtitle
    {
        get
        {
            if (OlaFunctionsByComponentId.TryGetValue(ComponentId, out OlaFunctionDescriptor? olaFunction))
            {
                string moduleName = OlaModulesById.TryGetValue(olaFunction.ModuleId, out OlaModuleDescriptor? module)
                    ? module.DisplayName
                    : olaFunction.ModuleName;
                return $"欧拉函数 · {moduleName} · {RiskDisplayName} · {VerificationDisplayName}";
            }

            if (AutoTinyCapabilitiesByComponentId.TryGetValue(ComponentId, out AutoTinyCapabilityDefinition? capability))
            {
                return $"兼容能力 · {DisplayPlainCategory(capability.Category)} · {RiskDisplayName} · {VerificationDisplayName}";
            }

            return $"内置组件 · {RiskDisplayName} · {VerificationDisplayName}";
        }
    }

    public string Category { get; }

    public string RiskLevel { get; }

    public string RiskDisplayName => RiskLevel switch
    {
        "High" => "高风险",
        "Medium" => "中风险",
        "Low" => "低风险",
        "Critical" => "严重风险",
        _ => RiskLevel
    };

    public string Verification { get; }

    public string SearchText { get; }

    public string VerificationDisplayName => Verification switch
    {
        "VerifiedPure" => "纯组件",
        "VerifiedRuntime" => "可运行",
        "ManifestOnly" => "安全占位",
        _ => Verification
    };

    public string ActionClassName => $"AutoTinyClone.Components.{ToPascalIdentifier(ComponentId)}";

    public IReadOnlyDictionary<string, string> DefaultParameters { get; }

    public static ComponentTemplateViewModel FromDefinition(ComponentDefinition definition)
    {
        return new ComponentTemplateViewModel(
            definition.CanonicalName,
            DisplayComponentName(definition.CanonicalName),
            DisplayCategory(definition.Category),
            definition.Risk.Level.ToString(),
            definition.VerificationStatus.ToString(),
            CreateSearchText(definition),
            CreateDefaultParameters(definition));
    }

    private static string CreateSearchText(ComponentDefinition definition)
    {
        OlaFunctionsByComponentId.TryGetValue(definition.CanonicalName, out OlaFunctionDescriptor? olaFunction);
        AutoTinyCapabilitiesByComponentId.TryGetValue(definition.CanonicalName, out AutoTinyCapabilityDefinition? autoTinyCapability);

        return string.Join(" ", new[]
            {
                definition.CanonicalName,
                DisplayComponentName(definition.CanonicalName),
                DisplayCategory(definition.Category),
                definition.Risk.Level.ToString(),
                definition.VerificationStatus.ToString(),
                olaFunction?.ApiName ?? string.Empty,
                olaFunction?.ModuleName ?? string.Empty,
                autoTinyCapability?.Id ?? string.Empty,
                autoTinyCapability?.Description ?? string.Empty
            }
            .Concat(definition.Aliases.Select(alias => alias.Name))
            .Concat(olaFunction?.Aliases ?? [])
            .Concat(definition.Schema.Parameters.Keys));
    }

    private static IReadOnlyDictionary<string, string> CreateDefaultParameters(ComponentDefinition definition)
    {
        return definition.Schema.Parameters.ToDictionary(
            parameter => parameter.Key,
            parameter => DefaultValue(parameter.Key, parameter.Value.Type),
            StringComparer.Ordinal);
    }

    private static string DefaultValue(string name, string type)
    {
        return name switch
        {
            "message" => "请输入日志内容",
            "milliseconds" => "1000",
            "name" => "变量名",
            "value" => "变量值",
            "input" => "输入文本",
            "mode" => "none",
            "output" => "result",
            "json" => "{}",
            "path" => "outputs/result.txt",
            "content" => "自动化输出内容",
            "url" => "https://example.com",
            "method" => "GET",
            "targetRef" => "desktop",
            "windowSelector" => "窗口标题或进程名",
            "bindingProfile" => "default",
            "captureBackend" => "manifest",
            "roi" => "0,0,800,600",
            "imageRef" => "assets/template.png",
            "threshold" => "0.90",
            "color" => "#FFFFFF",
            "x" => "0",
            "y" => "0",
            "text" => "输入文本",
            "language" => "zh-CN",
            "device" => "设备序列号",
            "action" => "noop",
            "fileName" => "tool.exe",
            "arguments" => string.Empty,
            "code" => string.Empty,
            "rows" => "[]",
            "count" => "1",
            "itemVariable" => "item",
            "indexVariable" => "index",
            "variable" => "变量名",
            "condition" => "true",
            _ when type.Equals("integer", StringComparison.OrdinalIgnoreCase) => "0",
            _ when type.Equals("number", StringComparison.OrdinalIgnoreCase) => "0",
            _ when type.Equals("boolean", StringComparison.OrdinalIgnoreCase) => "false",
            _ when type.Equals("array", StringComparison.OrdinalIgnoreCase) => "[]",
            _ => string.Empty
        };
    }

    private static string DisplayComponentName(string componentId)
    {
        if (OlaFunctionsByComponentId.TryGetValue(componentId, out OlaFunctionDescriptor? olaFunction))
        {
            return olaFunction.DisplayName;
        }

        if (AutoTinyCapabilitiesByComponentId.TryGetValue(componentId, out AutoTinyCapabilityDefinition? autoTinyCapability))
        {
            return autoTinyCapability.DisplayName;
        }

        return componentId switch
        {
            "log" => "记录日志",
            "start" => "开始",
            "delay" => "等待",
            "set-variable" => "设置变量",
            "if" => "条件判断",
            "else" => "否则",
            "loop" => "循环",
            "break" => "跳出循环",
            "continue" => "继续循环",
            "stop-flow" => "停止流程",
            "step-group" => "步骤组",
            "transform-text" => "文本转换",
            "json-query" => "JSON 查询",
            "table-loop" => "表格循环",
            "file-read" => "读取文件",
            "file-write" => "写入文件",
            "file-delete" => "删除文件",
            "http-request" => "HTTP 请求",
            "run-process" => "运行进程",
            "euler-window-plugin" => "欧拉窗口插件",
            "screenshot" => "截图识别",
            "ocr" => "OCR 识字",
            "find-image" => "找图",
            "color-detect" => "颜色识别",
            "click" => "桌面点击",
            "keyboard-input" => "键盘输入",
            "script" => "脚本",
            "window" => "窗口",
            "find-window" => "查找窗口",
            "bind-window" => "后台窗口绑定",
            "window-screenshot" => "后台窗口截图",
            "window-click" => "后台窗口点击",
            "mobile" => "移动端动作",
            "browser" => "浏览器动作",
            _ => componentId
        };
    }

    private static string DisplayCategory(string category)
    {
        if (category.StartsWith("ola/", StringComparison.OrdinalIgnoreCase))
        {
            string moduleId = category["ola/".Length..];
            string moduleName = OlaModulesById.TryGetValue(moduleId, out OlaModuleDescriptor? module)
                ? module.DisplayName
                : moduleId;
            return $"欧拉 / {moduleName}";
        }

        if (category.StartsWith("autotiny/", StringComparison.OrdinalIgnoreCase))
        {
            return $"兼容 / {DisplayCategory(category["autotiny/".Length..])}";
        }

        return category switch
        {
            _ => DisplayPlainCategory(category)
        };
    }

    private static string DisplayPlainCategory(string category)
    {
        return category switch
        {
            "desktop" => "桌面",
            "vision" => "图像识别",
            "diagnostics" => "诊断",
            "control" => "控制",
            "timing" => "时间",
            "state" => "状态",
            "data" => "数据",
            "filesystem" => "文件",
            "network" => "网络",
            "process" => "进程",
            "desktop-vision" => "桌面视觉",
            "desktop-input" => "桌面输入",
            "scripting" => "脚本",
            "desktop-window" => "窗口",
            "mobile" => "移动端",
            "browser" => "浏览器",
            _ => "通用"
        };
    }

    private static string ToPascalIdentifier(string componentId)
    {
        return string.Concat(componentId
            .Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => string.Concat(part[..1].ToUpperInvariant(), part[1..])));
    }
}