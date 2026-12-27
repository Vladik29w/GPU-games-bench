using GpuGamesBench.Cli;
using GpuGamesBench.Cli.Commands;
using GpuGamesBench.Cli.Services;

if (args.Length == 0 || args[0] is "--help" or "-h" or "help")
{
    ConsoleOutput.PrintHelp();
    return 0;
}

var command = args[0].ToLowerInvariant();
var opts = CliOptionParser.Parse(args[1..]);

if (opts.ContainsKey("help") || opts.ContainsKey("h"))
{
    ConsoleOutput.PrintHelp();
    return 0;
}

try
{
    var config = CliConfig.Load();
    if (opts.GetValueOrDefault("provider") is { Length: > 0 } cliProvider)
    {
        config.Provider = cliProvider.Trim();
    }

    if (opts.ContainsKey("keep-frames"))
    {
        config.Frames.KeepTempFrames = true;
    }

    using var httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };

    var api = new BackendApiClient(httpClient, config.Api);
    var youtube = new YouTubeService(httpClient, config.YouTube);
    var gemini = new GeminiClient(httpClient, config.Gemini);
    var rejectedStore = RejectedVideoStore.Load(config.RejectedCachePath);

    var providerKey = config.Provider.Trim().ToLowerInvariant();
    IBenchmarkAnalyzer analyzer = providerKey switch
    {
        "azure" or "azureopenai" or "azure-openai" or "openai" =>
            new AzureFrameBenchmarkAnalyzer(
                new VideoFrameExtractor(config.Frames),
                new AzureOpenAiClient(httpClient, config.AzureOpenAI)),
        "gemini" => gemini,
        _ => throw new InvalidOperationException(
            $"Unknown provider '{config.Provider}'. Expected 'AzureOpenAI' (or 'azure') or 'Gemini'.")
    };

    var useGeminiBatch = providerKey == "gemini" || command == "batch-collect";
    var pipeline = new VideoProcessingPipeline(
        analyzer,
        api,
        youtube,
        rejectedStore,
        geminiBatchClient: useGeminiBatch ? gemini : null,
        geminiOptions: useGeminiBatch ? config.Gemini : null);

    return command switch
    {
        "parse" => await new ParseCommand(pipeline).ExecuteAsync(opts),
        "batch" => await new BatchCommand(pipeline).ExecuteAsync(opts),
        "batch-collect" => await new BatchCommand(pipeline).ExecuteCollectAsync(opts),
        "search" => await new SearchCommand(pipeline, youtube).ExecuteAsync(opts),
        "delete" => await new DeleteCommand(api).ExecuteAsync(opts),
        _ => ConsoleOutput.Fail($"Unknown command '{command}'. Run with --help.")
    };
}
catch (Exception ex)
{
    return ConsoleOutput.Fail(ex.Message);
}
