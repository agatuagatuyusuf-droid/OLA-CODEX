using System.Net;

namespace AutoTinyClone.Service.Security;

public sealed class LoopbackOnlyMiddleware
{
    private readonly RequestDelegate _next;

    public LoopbackOnlyMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var remoteIpAddress = context.Connection.RemoteIpAddress;
        if (remoteIpAddress is null)
        {
            var requestServices = context.RequestServices;
            var configuration = requestServices is null ? null : requestServices.GetService<IConfiguration>();
            if (configuration?.GetValue<bool>("AutoTinyClone:AllowUnknownLoopbackAddress") == true)
            {
                await _next(context);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (!IPAddress.IsLoopback(remoteIpAddress))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        await _next(context);
    }
}