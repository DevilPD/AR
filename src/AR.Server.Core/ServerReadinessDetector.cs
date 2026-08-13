using System.Text.RegularExpressions;

namespace AR.Server.Core;

public static partial class ServerReadinessDetector
{
    [GeneratedRegex(@"\bDone \([^)]+\)!", RegexOptions.CultureInvariant)]
    private static partial Regex DonePattern();

    public static bool IsReadyLine(string line) => DonePattern().IsMatch(line);
}
