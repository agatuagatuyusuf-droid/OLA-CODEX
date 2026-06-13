using AutoTinyClone.Components;
using AutoTinyClone.Knowledge;

namespace AutoTinyClone.Knowledge.Tests;

public sealed class ComponentKnowledgeBaseTests
{
    [Fact]
    public void CatalogBuildsCapabilitiesFromComponentRegistry()
    {
        var knowledgeBase = ComponentKnowledgeBase.FromRegistry(BuiltInComponentRegistry.Default);

        var click = knowledgeBase.GetCapability("click");

        Assert.Equal("desktop-input", click.Category);
        Assert.Equal(RiskLevel.High, click.RiskLevel);
        Assert.Equal(TargetRequirement.Desktop, click.TargetRequirement);
    }

    [Fact]
    public void SearchMatchesAliasCategoryAndParameterNames()
    {
        var knowledgeBase = ComponentKnowledgeBase.FromRegistry(BuiltInComponentRegistry.Default);

        var aliasMatches = knowledgeBase.Search("print").Select(match => match.CanonicalName).ToArray();
        var categoryMatches = knowledgeBase.Search("desktop").Select(match => match.CanonicalName).ToArray();
        var parameterMatches = knowledgeBase.Search("message").Select(match => match.CanonicalName).ToArray();

        Assert.Contains("log", aliasMatches);
        Assert.Contains("click", categoryMatches);
        Assert.Contains("log", parameterMatches);
    }

    [Fact]
    public void RecipesMatchWindowTargetIntent()
    {
        var knowledgeBase = ComponentKnowledgeBase.CreateDefault();

        var recipes = knowledgeBase.MatchRecipes("bind a background window then screenshot ocr image color ou-la and click safely");

        var recipe = Assert.Single(recipes, item => item.RecipeId == "window-target-ocr-click");
        Assert.Contains("euler-window-plugin", recipe.RequiredCapabilities);
        Assert.Contains("bind-window", recipe.RequiredCapabilities);
        Assert.Contains("ocr", recipe.RequiredCapabilities);
        Assert.Contains("find-image", recipe.RequiredCapabilities);
        Assert.Contains("color-detect", recipe.RequiredCapabilities);
        Assert.Contains("click", recipe.RequiredCapabilities);
    }

    [Fact]
    public void SearchMatchesChineseVisionAndEulerTerms()
    {
        var knowledgeBase = ComponentKnowledgeBase.FromRegistry(BuiltInComponentRegistry.Default);

        var eulerMatches = knowledgeBase.Search("欧拉").Select(match => match.CanonicalName).ToArray();
        var visionMatches = knowledgeBase.Search("识图").Select(match => match.CanonicalName).ToArray();
        var colorMatches = knowledgeBase.Search("颜色").Select(match => match.CanonicalName).ToArray();

        Assert.Contains("euler-window-plugin", eulerMatches);
        Assert.Contains("find-image", visionMatches);
        Assert.Contains("ocr", visionMatches);
        Assert.Contains("color-detect", colorMatches);
    }

    [Fact]
    public void ExplainsUnknownComponentAsFailure()
    {
        var knowledgeBase = ComponentKnowledgeBase.FromRegistry(BuiltInComponentRegistry.Default);

        Assert.Throws<KeyNotFoundException>(() => knowledgeBase.GetCapability("missing"));
    }
}