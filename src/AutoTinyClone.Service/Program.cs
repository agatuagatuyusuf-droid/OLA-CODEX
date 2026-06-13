using AutoTinyClone.Core;
using AutoTinyClone.Persistence;
using AutoTinyClone.Service;
using AutoTinyClone.Service.Contracts;
using AutoTinyClone.Service.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddSingleton<PreviewService>();
builder.Services.AddSingleton<ValidationService>();
builder.Services.AddSingleton<ApprovalService>();
builder.Services.AddSingleton<RunEventStream>();
builder.Services.AddSingleton<ExecutionQueue>();
builder.Services.AddSingleton<IAutoflowPackageRepository>(_ =>
{
    var storageRoot = builder.Configuration["AutoTinyClone:StorageRoot"];
    if (string.IsNullOrWhiteSpace(storageRoot))
    {
        storageRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AutoTinyClone",
            "ServiceStorage");
    }

    return new FileAutoflowPackageRepository(storageRoot);
});
builder.Services.AddSingleton<IAutoTinyCloneFacade, AutoTinyCloneFacade>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseMiddleware<LoopbackOnlyMiddleware>();
app.UseMiddleware<TokenAuthMiddleware>();

app.MapGet("/health", (IAutoTinyCloneFacade facade) => facade.GetHealth());

app.MapGet("/components", (IAutoTinyCloneFacade facade) => facade.GetComponents());

app.MapGet("/capabilities", (IAutoTinyCloneFacade facade) => facade.GetCapabilities());

app.MapGet("/ola/catalog", (IAutoTinyCloneFacade facade) => facade.GetOlaCatalog());

app.MapGet("/ola/runtime", (IAutoTinyCloneFacade facade) => facade.GetOlaRuntimeHealth());

app.MapGet("/ola/functions/{apiName}", (IAutoTinyCloneFacade facade, string apiName) =>
{
    return ToHttpResult(facade.GetOlaFunction(apiName));
});

app.MapGet("/autotiny/capabilities", (IAutoTinyCloneFacade facade) => facade.GetAutoTinyCapabilities());

app.MapPost("/flows/preview", (IAutoTinyCloneFacade facade, FlowPreviewRequest request) =>
{
    return Results.Ok(facade.Preview(request));
});

app.MapPost("/flows/validate", (IAutoTinyCloneFacade facade, ValidatePlanRequest request) =>
{
    return ToHttpResult(facade.Validate(request));
});

app.MapPost("/approval-challenges/{challengeId}/grant", (IAutoTinyCloneFacade facade, string challengeId, ApprovalRequest request) =>
{
    return ToHttpResult(facade.ApproveChallenge(challengeId, request));
});

app.MapPost("/approval-challenges/{challengeId}/deny", (IAutoTinyCloneFacade facade, string challengeId) =>
{
    return ToHttpResult(facade.DenyApproval(challengeId));
});

app.MapPost("/runs", async (IAutoTinyCloneFacade facade, RunRequest request, CancellationToken cancellationToken) =>
{
    return ToHttpResult(await facade.RunAsync(request, cancellationToken));
});

app.MapGet("/runs/events", (IAutoTinyCloneFacade facade) => facade.GetEvents());

app.MapGet("/runs/{runId}/events", (IAutoTinyCloneFacade facade, string runId) => facade.GetEvents(runId));

app.MapPost("/runs/{runId}/cancel", (IAutoTinyCloneFacade facade, string runId) =>
{
    return ToHttpResult(facade.Cancel(runId));
});

app.MapGet("/runs/{runId}/evidence", (IAutoTinyCloneFacade facade, string runId) =>
{
    return ToHttpResult(facade.GetEvidence(runId));
});

app.MapPost("/packages", async (IAutoTinyCloneFacade facade, AutoflowPackage package, CancellationToken cancellationToken) =>
{
    return ToHttpResult(await facade.SavePackageAsync(package, cancellationToken));
});

app.MapGet("/packages", async (IAutoTinyCloneFacade facade, CancellationToken cancellationToken) =>
{
    return Results.Ok(await facade.ListPackagesAsync(cancellationToken));
});

app.MapGet("/packages/{packageId}", async (IAutoTinyCloneFacade facade, string packageId, CancellationToken cancellationToken) =>
{
    return ToHttpResult(await facade.LoadPackageAsync(packageId, cancellationToken));
});

app.MapGet("/audit", (IAutoTinyCloneFacade facade) => facade.GetAuditRecords());

app.MapGet("/audit/completion", (IAutoTinyCloneFacade facade) => facade.GetCompletionAudit());

app.Run();

static IResult ToHttpResult<T>(FacadeResult<T> result)
{
    return result.Status switch
    {
        FacadeStatus.Ok => Results.Ok(result.Value),
        FacadeStatus.NotFound => Results.NotFound(new ErrorResponse("not_found", result.Message)),
        FacadeStatus.Conflict => Results.Conflict(new ErrorResponse("conflict", result.Message)),
        FacadeStatus.Forbidden => Results.Json(new ErrorResponse("forbidden", result.Message), statusCode: StatusCodes.Status403Forbidden),
        FacadeStatus.WaitingApproval => Results.Json(result.Value, statusCode: StatusCodes.Status202Accepted),
        _ => Results.Json(new ErrorResponse("error", result.Message), statusCode: StatusCodes.Status500InternalServerError)
    };
}

public partial class Program;