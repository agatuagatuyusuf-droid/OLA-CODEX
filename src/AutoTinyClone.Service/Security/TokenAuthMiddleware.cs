using System.Security.Cryptography;

using AutoTinyClone.Service.Contracts;

namespace AutoTinyClone.Service.Security;

public sealed class TokenAuthMiddleware
{
    public const string HeaderName = "X-AutoTinyClone-Token";
    public const string UiApprovalHeaderName = "X-AutoTinyClone-Ui-Approval-Token";
    public const string ServiceTokenConfigurationKey = "AutoTinyClone:ServiceToken";
    public const string UiApprovalTokenConfigurationKey = "AutoTinyClone:UiApprovalToken";
    public const string ServiceTokenEnvironmentVariable = "AUTOTINYCLONE_SERVICE_TOKEN";
    public const string UiApprovalTokenEnvironmentVariable = "AUTOTINYCLONE_UI_APPROVAL_TOKEN";
    private static readonly Lazy<string> GeneratedServiceToken = new(CreateGeneratedToken);
    private static readonly Lazy<string> GeneratedUiApprovalToken = new(CreateGeneratedToken);
    private readonly RequestDelegate _next;

    public TokenAuthMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/health")
        {
            await _next(context);
            return;
        }

        var isApprovalGrant = context.Request.Path.StartsWithSegments("/approval-challenges") &&
            context.Request.Path.Value?.EndsWith("/grant", StringComparison.OrdinalIgnoreCase) == true;

        var headerName = isApprovalGrant ? UiApprovalHeaderName : HeaderName;
        var expectedToken = isApprovalGrant
            ? ResolveToken(
                context,
                UiApprovalTokenConfigurationKey,
                UiApprovalTokenEnvironmentVariable,
                GeneratedUiApprovalToken.Value)
            : ResolveToken(
                context,
                ServiceTokenConfigurationKey,
                ServiceTokenEnvironmentVariable,
                GeneratedServiceToken.Value);

        if (!context.Request.Headers.TryGetValue(headerName, out var values) ||
            values.Count != 1 ||
            values[0] != expectedToken)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new ErrorResponse("unauthorized", $"Missing or invalid {headerName}."));
            return;
        }

        await _next(context);
    }

    private static string ResolveToken(
        HttpContext context,
        string configurationKey,
        string environmentVariable,
        string generatedFallback)
    {
        var configuration = context.RequestServices.GetRequiredService<IConfiguration>();
        var configuredToken = configuration[configurationKey];
        if (!string.IsNullOrWhiteSpace(configuredToken))
        {
            return configuredToken;
        }

        var environmentToken = Environment.GetEnvironmentVariable(environmentVariable);
        return string.IsNullOrWhiteSpace(environmentToken) ? generatedFallback : environmentToken;
    }

    private static string CreateGeneratedToken()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    }
}