using System.Text.RegularExpressions;

namespace BookClubBuddy.RAG.Ingestion;

public sealed partial class TextNormalizer
{
    public string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var normalized = text
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');

        normalized = TrailingWhitespaceRegex().Replace(normalized, string.Empty);
        normalized = ExcessiveBlankLinesRegex().Replace(normalized, "\n\n");

        return normalized.Trim();
    }

    [GeneratedRegex(@"[ \t]+(?=\n)", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingWhitespaceRegex();

    [GeneratedRegex(@"\n{3,}", RegexOptions.CultureInvariant)]
    private static partial Regex ExcessiveBlankLinesRegex();
}
