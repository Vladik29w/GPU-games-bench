using System.Security.Cryptography;
using System.Text;

namespace GpuGamesBench.Api.Filters;

public sealed class AdminAuthFilter(IConfiguration configuration) : IEndpointFilter
{
    private const string HeaderName = "X-Admin-Secret";

    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var configuredSecret = configuration["Admin:Secret"];
        if (string.IsNullOrWhiteSpace(configuredSecret))
        {
            return ValueTask.FromResult<object?>(
                Results.Problem("Admin authentication secret is not configured.", statusCode: StatusCodes.Status500InternalServerError));
        }

        if (!context.HttpContext.Request.Headers.TryGetValue(HeaderName, out var headerValues) ||
            headerValues.Count != 1)
        {
            return ValueTask.FromResult<object?>(Results.Unauthorized());
        }

        var providedSecret = headerValues.ToString();
        if (string.IsNullOrEmpty(providedSecret))
        {
            return ValueTask.FromResult<object?>(Results.Unauthorized());
        }

        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(configuredSecret));
        var providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(providedSecret));

        if (!CryptographicOperations.FixedTimeEquals(expectedHash, providedHash))
        {
            return ValueTask.FromResult<object?>(Results.Unauthorized());
        }

        return next(context);
    }
}
