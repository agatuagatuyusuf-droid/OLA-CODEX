using AutoTinyClone.Components;

namespace AutoTinyClone.Knowledge;

public sealed record CapabilityDescriptor(
    string CanonicalName,
    string Version,
    string Category,
    RiskLevel RiskLevel,
    TargetRequirement TargetRequirement,
    VerificationStatus VerificationStatus,
    IReadOnlyList<string> Aliases,
    IReadOnlyList<string> ParameterNames,
    string Summary);

public sealed record FlowRecipe(
    string RecipeId,
    string Title,
    IReadOnlyList<string> IntentKeywords,
    IReadOnlyList<string> RequiredCapabilities,
    IReadOnlyList<string> SafetyNotes);

public sealed class ComponentKnowledgeBase
{
    private readonly Dictionary<string, CapabilityDescriptor> _capabilities;
    private readonly IReadOnlyList<FlowRecipe> _recipes;

    public ComponentKnowledgeBase(IEnumerable<CapabilityDescriptor> capabilities, IEnumerable<FlowRecipe> recipes)
    {
        _capabilities = capabilities.ToDictionary(item => item.CanonicalName, StringComparer.OrdinalIgnoreCase);
        _recipes = recipes.ToArray();
    }

    public IReadOnlyList<CapabilityDescriptor> Capabilities => _capabilities.Values.OrderBy(item => item.CanonicalName, StringComparer.OrdinalIgnoreCase).ToArray();

    public IReadOnlyList<FlowRecipe> Recipes => _recipes;

    public static ComponentKnowledgeBase CreateDefault()
    {
        return FromRegistry(BuiltInComponentRegistry.Default);
    }

    public static ComponentKnowledgeBase FromRegistry(IComponentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return new ComponentKnowledgeBase(
            registry.Definitions.Select(ToCapability),
            CreateDefaultRecipes());
    }

    public CapabilityDescriptor GetCapability(string canonicalName)
    {
        if (_capabilities.TryGetValue(canonicalName, out var capability))
        {
            return capability;
        }

        throw new KeyNotFoundException($"Capability '{canonicalName}' was not found.");
    }

    public IReadOnlyList<CapabilityDescriptor> Search(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Capabilities;
        }

        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return Capabilities
            .Where(capability => terms.Any(term => Matches(capability, term)))
            .OrderBy(capability => capability.RiskLevel)
            .ThenBy(capability => capability.CanonicalName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public IReadOnlyList<FlowRecipe> MatchRecipes(string intent)
    {
        if (string.IsNullOrWhiteSpace(intent))
        {
            return [];
        }

        var terms = intent.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return _recipes
            .Select(recipe => new
            {
                Recipe = recipe,
                Score = terms.Count(term => recipe.IntentKeywords.Any(keyword => keyword.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || term.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
            })
            .Where(item => item.Score > 0)
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Recipe.RecipeId, StringComparer.OrdinalIgnoreCase)
            .Select(item => item.Recipe)
            .ToArray();
    }

    private static CapabilityDescriptor ToCapability(ComponentDefinition definition)
    {
        return new CapabilityDescriptor(
            definition.CanonicalName,
            definition.Version,
            definition.Category,
            definition.Risk.Level,
            definition.TargetRequirement,
            definition.VerificationStatus,
            definition.Aliases.Select(alias => alias.Name).ToArray(),
            definition.Schema.Parameters.Keys.ToArray(),
            string.IsNullOrWhiteSpace(definition.Risk.Reason)
                ? $"{definition.CanonicalName} 组件，分类：{definition.Category}。"
                : definition.Risk.Reason);
    }

    private static bool Matches(CapabilityDescriptor capability, string term)
    {
        return capability.CanonicalName.Contains(term, StringComparison.OrdinalIgnoreCase)
            || capability.Category.Contains(term, StringComparison.OrdinalIgnoreCase)
            || capability.Aliases.Any(alias => alias.Contains(term, StringComparison.OrdinalIgnoreCase))
            || capability.ParameterNames.Any(parameter => parameter.Contains(term, StringComparison.OrdinalIgnoreCase))
            || capability.Summary.Contains(term, StringComparison.OrdinalIgnoreCase)
            || capability.TargetRequirement.ToString().Contains(term, StringComparison.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<FlowRecipe> CreateDefaultRecipes()
    {
        return
        [
            new FlowRecipe(
                "window-target-ocr-click",
                "绑定窗口、截图识别、OCR/找图/颜色判断和受控点击",
                ["window", "bind", "background", "screenshot", "ocr", "image", "click", "ou-la", "欧拉", "识图", "颜色"],
                ["euler-window-plugin", "bind-window", "screenshot", "ocr", "find-image", "color-detect", "click", "keyboard-input"],
                ["必须通过 TargetToken 同目标校验。", "桌面输入和视觉识别都需要审批。"]),
            new FlowRecipe(
                "http-json-file",
                "获取 HTTP 数据并写入结构化结果",
                ["http", "api", "json", "file", "export"],
                ["http-request", "file-write"],
                ["网络访问和文件写入都需要限定范围审批。"]),
            new FlowRecipe(
                "mobile-readiness",
                "登记移动设备目标并校验就绪状态",
                ["mobile", "device", "android", "adb", "screenshot"],
                ["mobile"],
                ["必须提供设备序列号。", "不使用全局固定采集端口。"])
        ];
    }
}