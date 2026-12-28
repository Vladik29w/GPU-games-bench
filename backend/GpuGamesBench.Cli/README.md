# GpuGamesBench.Cli

.NET 10 CLI benchmark parser for **GPU Games Bench**. Fetches YouTube benchmark metadata via YouTube Data API v3, downloads only the final **3-second tail** of each chapter via a single batched `yt-dlp --download-sections` stream-copy call (no full video download, no re-encoding), extracts **3 JPEG frames** (1s interval, max 720p by default, configurable) with local `ffmpeg -sseof`, sends frames to **Azure AI Foundry (`gpt-6-luna`)** via `/openai/v1/responses` with strict JSON Structured Outputs, logs exact token usage (including cached/image/reasoning tokens), validates extracted FPS runs against shared enum contracts, and ingests them into `GpuGamesBench.Api`.

The legacy `Gemini` provider remains available via `--provider gemini` (or `BENCH_PROVIDER=Gemini`), including async Batch API (`--mode api`).

## Prerequisites

For the default `AzureOpenAI` frame-based provider, install `yt-dlp` and `ffmpeg` (e.g. `winget install yt-dlp.yt-dlp Gyan.FFmpeg`) or set `YTDLP_PATH` / `FFMPEG_PATH`.

## Configuration

Keep API keys in gitignored [`appsettings.Local.json`](./appsettings.Local.json) (overlaid on [`appsettings.json`](./appsettings.json)) or pass them via environment variables:

| Setting | Env Variable | Default |
|---|---|---|
| `Provider` | `BENCH_PROVIDER` | `AzureOpenAI` |
| `Api:BaseUrl` | `Api__BaseUrl` | `http://localhost:5136` |
| `Api:AdminSecret` | `BENCH_ADMIN_SECRET` | `dev-admin-secret` |
| `RejectedCachePath` | `BENCH_REJECTED_CACHE` | `rejected-videos.json` |
| `AzureOpenAI:Endpoint` | `AZURE_OPENAI_ENDPOINT` | `""` |
| `AzureOpenAI:ApiKey` | `AZURE_OPENAI_API_KEY` | `""` |
| `AzureOpenAI:Deployment` | `AZURE_OPENAI_DEPLOYMENT` | `gpt-6-luna` |
| `AzureOpenAI:ReasoningEffort` | `AzureOpenAI__ReasoningEffort` | `low` |
| `AzureOpenAI:ImageDetail` | `AzureOpenAI__ImageDetail` | `high` |
| `AzureOpenAI:MaxOutputTokens` | `AzureOpenAI__MaxOutputTokens` | `4096` |
| `AzureOpenAI:ClipsPerRequest` | `AzureOpenAI__ClipsPerRequest` | `6` |
| `AzureOpenAI:TailWindowSec` | `AzureOpenAI__TailWindowSec` | `6` |
| `AzureOpenAI:AllowFullVideoFallback` | `AzureOpenAI__AllowFullVideoFallback` | `false` |
| `AzureOpenAI:MaxFullVideoDurationSec` | `AzureOpenAI__MaxFullVideoDurationSec` | `1200` |
| `AzureOpenAI:MaxDescriptionChars` | `AzureOpenAI__MaxDescriptionChars` | `500` |
| `AzureOpenAI:RequestsPerMinute` | `AzureOpenAI__RequestsPerMinute` | `30` |
| `Frames:YtDlpPath` | `YTDLP_PATH` | `yt-dlp` |
| `Frames:FfmpegPath` | `FFMPEG_PATH` | `ffmpeg` |
| `Frames:JsRuntime` | `Frames__JsRuntime` | `""` (auto) |
| `Frames:FramesPerChapter` | `Frames__FramesPerChapter` | `3` |
| `Frames:FrameIntervalSec` | `Frames__FrameIntervalSec` | `2` |
| `Frames:MaxFrameHeight` | `Frames__MaxFrameHeight` | `720` |
| `Frames:JpegQuality` | `Frames__JpegQuality` | `4` |
| `Frames:MaxParallelChapters` | `Frames__MaxParallelChapters` | `3` |
| `Frames:MaxFullVideoFrames` | `Frames__MaxFullVideoFrames` | `24` |
| `Frames:EnableMidpointFallback` | `Frames__EnableMidpointFallback` | `true` |
| `Frames:FallbackFramesPerChapter` | `Frames__FallbackFramesPerChapter` | `2` |
| `Frames:MinFallbackChapterDurationSec` | `Frames__MinFallbackChapterDurationSec` | `15` |
| `Frames:CookiesFromBrowser` | `YTDLP_COOKIES_FROM_BROWSER` | `""` |
| `Frames:KeepTempFrames` | `Frames__KeepTempFrames` | `false` |
| `Gemini:ApiKey` | `GEMINI_API_KEY` | `""` |
| `Gemini:Model` | `Gemini__Model` | `gemini-3.8-flash` |
| `YouTube:ApiKey` | `YOUTUBE_API_KEY` | `""` |

## Usage

```powershell
# Parse a single video with Azure OpenAI (gpt-6-luna) + frame extraction (default)
dotnet run --project backend/GpuGamesBench.Cli -- parse --url "https://youtu.be/VIDEO_ID" --gpu rtx-5060-8gb --dry-run

# Keep extracted JPEG frames on disk for visual inspection
dotnet run --project backend/GpuGamesBench.Cli -- parse --url "https://youtu.be/VIDEO_ID" --keep-frames --dry-run

# Parse with legacy Gemini video provider
dotnet run --project backend/GpuGamesBench.Cli -- parse --url "https://youtu.be/VIDEO_ID" --provider gemini --force

# Parse an un-chaptered video explicitly (uses embedded yt-dlp chapters if present, else uniform sampling)
dotnet run --project backend/GpuGamesBench.Cli -- parse --url "https://youtu.be/VIDEO_ID" --allow-full-video

# Batch parse a list of curated URLs (sync mode for Azure OpenAI or Gemini)
dotnet run --project backend/GpuGamesBench.Cli -- batch --file urls.txt

# Batch parse via official Gemini Batch API (-50% async queue, Gemini provider only)
dotnet run --project backend/GpuGamesBench.Cli -- batch --file urls.txt --provider gemini --mode api --out job.json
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
