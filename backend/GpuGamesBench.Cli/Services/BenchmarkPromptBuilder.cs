using System.Text;
using GpuGamesBench.Cli.Models;
using GpuGamesBench.Contracts;

namespace GpuGamesBench.Cli.Services;

public static class BenchmarkPromptBuilder
{
    public static string BuildSystemPrompt(IReadOnlyList<GpuDto> gpus, IReadOnlyList<GameDto> games, bool isFrameMode = false)
    {
        var sb = new StringBuilder();
        sb.AppendLine("""
            Strict PC desktop GPU benchmark extractor. Output JSON only matching schema.
            Rules:
            1. Read avg_fps & low_1pct directly from overlay (Afterburner/RTSS/MangoHud/PresentMon) or bar chart.
            2. Never estimate low_1pct from live FPS; if missing, set null.
            3. Multi-GPU videos: output runs for all desktop GPUs shown.
            4. Ignore menus, loading, cutscenes, 30fps-locked UI (set scene_type accurately). If ANY pause menu, settings screen, graphics options, benchmark button, or modal menu dialog is visible (e.g. RESUME, SAVE/LOAD GAME, SETTINGS, GRAPHICS, VIDEO, RUN BENCHMARK, DEFAULTS, QUIT GAME), ALWAYS set scene_type="menu" and NEVER "gameplay", even when a live FPS overlay (Afterburner/RTSS/MangoHud/PresentMon) is visible in the corner.
            5. Reject laptop/mobile GPUs; set is_valid_benchmark=false if no real desktop benchmark.
            6. Extract test_cpu if visible; set is_cpu_bottlenecked=true if clearly CPU-limited.
            7. timestamp_sec = absolute seconds from start of full video.
            8. warning_flag (<=48 chars) only for caveats like 'vram_limit' or 'preset_mismatch', else null.
            9. Standard 16:9 1080p/1440p/4k only. Never map 8K/720p/900p/5K/6K/ultrawide (21:9, 32:9); omit unsupported runs.
            10. DLAA or native-res AA -> upscaler_tech="native", upscaler_mode="native".
            11. Map Frame Gen accurately to off/2x/3x/4x/6x (never map 6x to 4x).
            12. Multi-clip request: at most 1 stabilized run per GPU per valid clip (prefer latest clear gameplay/chart frame).
            13. Preset mapping: map top presets (Extreme/Max/Insane/Nightmare) to "max" (Cyberpunk 2077 RT Overdrive -> "ultra" with rt_level="path_tracing"). If only 1-2 minor VRAM tweaks differ from the base preset (e.g. "Extreme / Ultra Textures", "Extreme / High Textures & Geometry"), keep preset="max" and set a short warning_flag (e.g. "textures_ultra", "tex_geom_high") instead of "custom". Use "custom" only for heavily mixed settings.
            14. Map XeSS UQ -> upscaler_mode="ultra_quality" and UQP/UP -> "ultra_performance".
            15. Omit runs with an artificial FPS cap / FPS lock (e.g., "60 FPS Lock", "70 FPS Lock", "FPS Cap") so uncapped GPU performance is not polluted.
            16. Map Unreal Engine TSR upscaling (Quality/Balanced/Performance/Ultra Performance) to upscaler_tech="tsr" (never map TSR to "fsr"). Map "TSR Off" / "TSR Native" / 100% scale to upscaler_tech="native", upscaler_mode="native".
            """);

        if (isFrameMode)
        {
            sb.AppendLine("17. Input is still screenshots sampled from each chapter, each labeled with its chapter title and exact '@Xs' timestamp. Use the label's timestamp_sec and compare adjacent frames within a clip to avoid transient glitches or blurred digits. For every run, evaluate is_menu_or_settings_visible FIRST: set true if ANY pause menu, settings screen, graphics options, benchmark button, or modal menu UI is shown (even with an FPS overlay in the corner). Do NOT output a run for a chapter if its frames are only menus, settings, or loading screens.");
            sb.AppendLine("18. If the overlay displays a separate instantaneous/current FPS counter (e.g. 'FPS' above/beside 'FPS Avg' or 'AVG'), read that exact integer into live_fps (from the same chosen frame as avg_fps); otherwise set live_fps=null. Do NOT substitute live_fps for avg_fps.");
        }

        sb.AppendLine("\nGPU SLUGS (exact):");
        foreach (var gpu in gpus)
        {
            var mem = gpu.MemoryType.HasValue ? $" {gpu.MemoryType.Value.ToWire()}" : "";
            sb.AppendLine($"- {gpu.Slug} ({gpu.Vendor.ToWire()} {gpu.Name}, {gpu.VramGb}GB{mem})");
        }

        sb.AppendLine("\nGAME SLUGS (reuse if matching, else kebab-case):");
        foreach (var game in games)
        {
            sb.AppendLine($"- {game.Slug} | {game.Title}");
        }

        return sb.ToString();
    }
}
