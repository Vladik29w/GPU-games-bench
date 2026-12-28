using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GpuGamesBench.Cli.Models;
using GpuGamesBench.Contracts;

namespace GpuGamesBench.Cli.Services;

public sealed class BackendApiClient(HttpClient httpClient, ApiOptions options)
{
    private const string AdminSecretHeader = "X-Admin-Secret";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<GpuDto>> GetGpusAsync(CancellationToken ct = default)
    {
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, $"{options.BaseUrl}/api/gpus"), ct);
        await EnsureSuccessAsync(response, "GET /api/gpus", ct);
        return await response.Content.ReadFromJsonAsync<List<GpuDto>>(JsonOptions, ct) ?? [];
    }

    public async Task<IReadOnlyList<GameDto>> GetGamesAsync(CancellationToken ct = default)
    {
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, $"{options.BaseUrl}/api/games"), ct);
        await EnsureSuccessAsync(response, "GET /api/games", ct);
        return await response.Content.ReadFromJsonAsync<List<GameDto>>(JsonOptions, ct) ?? [];
    }

    public async Task<bool> VideoExistsAsync(string youtubeId, CancellationToken ct = default)
    {
        var url = $"{options.BaseUrl}/api/admin/videos/exists?youtubeId={Uri.EscapeDataString(youtubeId)}";
        using var response = await SendAsync(() => CreateAdminRequest(HttpMethod.Get, url), ct);
        await EnsureSuccessAsync(response, "GET /api/admin/videos/exists", ct);

        var dto = await response.Content.ReadFromJsonAsync<VideoExistsResponseDto>(JsonOptions, ct);
        return dto?.Exists ?? false;
    }

    public async Task<IngestResponseDto> IngestAsync(IngestRequestDto request, CancellationToken ct = default)
    {
        var url = $"{options.BaseUrl}/api/admin/ingest";
        using var response = await SendAsync(() =>
        {
            var req = CreateAdminRequest(HttpMethod.Post, url);
            req.Content = JsonContent.Create(request, options: JsonOptions);
            return req;
        }, ct);

        await EnsureSuccessAsync(response, "POST /api/admin/ingest", ct);
        return await response.Content.ReadFromJsonAsync<IngestResponseDto>(JsonOptions, ct)
            ?? throw new InvalidOperationException("Backend API returned an empty ingest response.");
    }

    public async Task<bool> DeleteVideoAsync(string youtubeId, CancellationToken ct = default)
    {
        var url = $"{options.BaseUrl}/api/admin/videos/{Uri.EscapeDataString(youtubeId)}";
        using var response = await SendAsync(() => CreateAdminRequest(HttpMethod.Delete, url), ct);

        if (response.StatusCode == HttpStatusCode.NotFound) return false;
        await EnsureSuccessAsync(response, $"DELETE /api/admin/videos/{youtubeId}", ct);
        return true;
    }

    private HttpRequestMessage CreateAdminRequest(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add(AdminSecretHeader, options.AdminSecret);
        return request;
    }

    private async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> factory, CancellationToken ct)
    {
        try
        {
            using var request = factory();
            return await httpClient.SendAsync(request, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException(
                $"Cannot reach backend API at '{options.BaseUrl}': {ex.Message}", ex);
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, string operation, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;

        var body = await response.Content.ReadAsStringAsync(ct);
        var excerpt = body.Length > 400 ? body[..400] : body;
        throw new InvalidOperationException($"Backend {operation} failed ({(int)response.StatusCode}): {excerpt}");
    }
}
