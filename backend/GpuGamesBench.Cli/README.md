# GpuGamesBench.Cli

.NET 10 CLI benchmark parser for **GPU Games Bench**. Fetches YouTube benchmark videos via YouTube Data API v3, extracts only the final **6-second tail window** of each chapter (configurable, with a 3s pre-transition buffer), bundles up to **10 clips per Gemini request** (with optional official **Batch API** `-50%` async mode), logs exact token usage (`usageMetadata`) + estimated cost, skips un-chaptered/untrusted/previously-rejected videos by default to avoid wasting tokens, validates extracted FPS runs against shared enum contracts, and ingests them into `GpuGamesBench.Api`.

## Configuration

Keep API keys in gitignored [`appsettings.Local.json`](./appsettings.Local.json) (overlaid on [`appsettings.json`](./appsettings.json)) or pass them via environment variables:

| Setting | Env Variable | Default |
|---|---|---|
| `Api:BaseUrl` | `Api__BaseUrl` | `http://localhost:5136` |
| `Api:AdminSecret` | `BENCH_ADMIN_SECRET` | `dev-admin-secret` |
| `RejectedCachePath` | `BENCH_REJECTED_CACHE` | `rejected-videos.json` |
| `Gemini:ApiKey` | `GEMINI_API_KEY` | `""` |
| `Gemini:Model` | `Gemini__Model` | `gemini-3.8-flash` |
| `Gemini:ThinkingLevel` | `Gemini__ThinkingLevel` | `LOW` |
| `Gemini:MaxOutputTokens` | `Gemini__MaxOutputTokens` | `6144` |
| `Gemini:ClipsPerRequest` | `Gemini__ClipsPerRequest` | `10` |
| `Gemini:TailWindowSec` | `Gemini__TailWindowSec` | `6` |
| `Gemini:VideoFps` | `Gemini__VideoFps` | `0.5` |
| `Gemini:AllowFullVideoFallback` | `Gemini__AllowFullVideoFallback` | `false` |
| `Gemini:MaxFullVideoDurationSec` | `Gemini__MaxFullVideoDurationSec` | `1200` |
| `Gemini:MaxDescriptionChars` | `Gemini__MaxDescriptionChars` | `500` |
| `Gemini:RequestsPerMinute` | `Gemini__RequestsPerMinute` | `10` |
| `Gemini:BatchPollIntervalSeconds` | `Gemini__BatchPollIntervalSeconds` | `15` |
| `YouTube:ApiKey` | `YOUTUBE_API_KEY` | `""` |

## Usage

```powershell
# Parse a single video (bundled clips, 6s tail per chapter, logs tokens + est. USD)
dotnet run --project backend/GpuGamesBench.Cli -- parse --url "https://youtu.be/VIDEO_ID" --gpu rtx-5060-8gb --force

# Parse an un-chaptered video explicitly (still respects VideoFps and MaxFullVideoDurationSec)
dotnet run --project backend/GpuGamesBench.Cli -- parse --url "https://youtu.be/VIDEO_ID" --allow-full-video

# Batch parse a list of curated URLs immediately (sync mode with multi-clip bundling + RPM pacing)
dotnet run --project backend/GpuGamesBench.Cli -- batch --file urls.txt

# Batch parse via official Gemini Batch API (-50% async queue, requires billing)
dotnet run --project backend/GpuGamesBench.Cli -- batch --file urls.txt --mode api --out job.json
dotnet run --project backend/GpuGamesBench.Cli -- batch-collect --job job.json --wait

# Search YouTube (whitelisted channels only by default; add --include-untrusted to override)
dotnet run --project backend/GpuGamesBench.Cli -- search --game "Cyberpunk 2077" --gpu rtx-4070-12gb --limit 5

# Delete ingested video + its benchmark runs
dotnet run --project backend/GpuGamesBench.Cli -- delete --youtube-id VIDEO_ID
```

Example `urls.txt`:

```text
# URL, optional gpu_slug hint
https://youtu.be/RxaLjSw4-wM, rtx-3080-ti-12gb
https://youtu.be/XEFzFdSqQuc, rtx-4070-12gb
https://youtu.be/o5a9t2WvBRc, rtx-5060-8gb
https://youtu.be/uMcPtv-FmWg, rx-9060-xt-16gb
```
