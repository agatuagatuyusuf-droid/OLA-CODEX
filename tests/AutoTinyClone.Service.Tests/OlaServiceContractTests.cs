using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace AutoTinyClone.Service.Tests;

public sealed class OlaServiceContractTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string TokenHeader = "X-AutoTinyClone-Token";
    private const string Token = "dev-token";
    private readonly WebApplicationFactory<Program> _factory;

    public OlaServiceContractTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AutoTinyClone:AllowUnknownLoopbackAddress"] = "true",
                    ["AutoTinyClone:ServiceToken"] = Token,
                    ["Ola:EnableRealRuntime"] = "false",
                    ["Automation:RequireBackgroundInput"] = "true",
                    ["Automation:RejectForegroundMouseSteal"] = "true"
                });
            });
        });
    }

    [Fact]
    public async Task Ola_catalog_endpoint_returns_official_modules_and_functions()
    {
        using var client = CreateAuthorizedClient();

        using var response = await client.GetAsync("/ola/catalog");

        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        JsonElement root = document.RootElement;
        Assert.True(root.GetProperty("functions").GetArrayLength() >= 850);
        Assert.Contains(root.GetProperty("modules").EnumerateArray(), item => item.GetProperty("id").GetString() == "window");
        Assert.Contains(root.GetProperty("modules").EnumerateArray(), item => item.GetProperty("id").GetString() == "ocr");
        Assert.Contains(root.GetProperty("modules").EnumerateArray(), item => item.GetProperty("id").GetString() == "driver-kernel");

        var bindWindow = root.GetProperty("functions").EnumerateArray()
            .Single(item => item.GetProperty("apiName").GetString() == "BindWindow");
        Assert.Equal("绑定窗口", bindWindow.GetProperty("displayName").GetString());
        Assert.True(bindWindow.GetProperty("supportsBackgroundInput").GetBoolean());
        Assert.True(bindWindow.GetProperty("requiresAdmin").GetBoolean());
    }

    [Fact]
    public async Task Ola_runtime_endpoint_reports_unavailable_without_fake_success()
    {
        using var client = CreateAuthorizedClient();

        using var response = await client.GetAsync("/ola/runtime");

        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("Unavailable", document.RootElement.GetProperty("provider").GetString());
        Assert.False(document.RootElement.GetProperty("isReady").GetBoolean());
        Assert.Contains("未配置", document.RootElement.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ola_function_endpoint_explains_schema_and_safety()
    {
        using var client = CreateAuthorizedClient();

        using var response = await client.GetAsync("/ola/functions/BindWindow");

        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        JsonElement function = document.RootElement;
        Assert.Equal("BindWindow", function.GetProperty("apiName").GetString());
        Assert.Equal("High", function.GetProperty("riskLevel").GetString());
        Assert.True(function.GetProperty("requiresApproval").GetBoolean());
        Assert.Contains(function.GetProperty("parameters").EnumerateArray(), item => item.GetProperty("name").GetString() == "hwnd");
    }

    [Fact]
    public async Task AutoTiny_capabilities_endpoint_covers_expected_feature_surface()
    {
        using var client = CreateAuthorizedClient();

        using var response = await client.GetAsync("/autotiny/capabilities");

        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        JsonElement capabilities = document.RootElement.GetProperty("capabilities");
        Assert.True(capabilities.GetArrayLength() >= 80);
        Assert.Contains(capabilities.EnumerateArray(), item => item.GetProperty("id").GetString() == "selenium");
        Assert.Contains(capabilities.EnumerateArray(), item => item.GetProperty("id").GetString() == "adb");
        Assert.Contains(capabilities.EnumerateArray(), item => item.GetProperty("id").GetString() == "excel");
        Assert.Contains(capabilities.EnumerateArray(), item => item.GetProperty("id").GetString() == "yolo");
        Assert.Contains(capabilities.EnumerateArray(), item => item.GetProperty("id").GetString() == "window-bind");
    }

    [Fact]
    public async Task Components_endpoint_includes_ola_and_autotiny_compatibility_components()
    {
        using var client = CreateAuthorizedClient();

        using var response = await client.GetAsync("/components");

        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var components = document.RootElement.EnumerateArray().ToArray();
        Assert.Contains(components, item => item.GetProperty("id").GetString() == "ola-bind-window");
        Assert.Contains(components, item => item.GetProperty("id").GetString() == "autotiny-selenium");
        Assert.Contains(components, item => item.GetProperty("id").GetString() == "autotiny-adb");
        Assert.True(components.Count(item => item.GetProperty("id").GetString()?.StartsWith("ola-", StringComparison.Ordinal) == true) >= 850);
    }

    [Fact]
    public async Task Protected_ola_endpoints_require_service_token()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/ola/catalog");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private HttpClient CreateAuthorizedClient()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(TokenHeader, Token);
        return client;
    }
}