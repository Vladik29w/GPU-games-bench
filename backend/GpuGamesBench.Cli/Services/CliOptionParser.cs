namespace GpuGamesBench.Cli.Services;

public static class CliOptionParser
{
    public static Dictionary<string, string?> Parse(string[] tokens)
    {
        var map = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (!IsOptionFlag(token)) continue;

            var trimmed = token.TrimStart('-');
            if (trimmed.Length == 0) continue;

            var eqIdx = trimmed.IndexOf('=');
            if (eqIdx > 0)
            {
                map[trimmed[..eqIdx]] = trimmed[(eqIdx + 1)..];
                continue;
            }

            if (i + 1 < tokens.Length && !IsOptionFlag(tokens[i + 1]))
            {
                map[trimmed] = tokens[++i];
            }
            else
            {
                map[trimmed] = null;
            }
        }

        return map;
    }

    private static bool IsOptionFlag(string token) =>
        token.StartsWith("--", StringComparison.Ordinal) ||
        token.Equals("-h", StringComparison.OrdinalIgnoreCase);
}
