using BookClubBuddy.Domain.Books;

namespace BookClubBuddy.RAG.Ingestion;

public sealed partial class TextNormalizer
{
    public string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return NormalizeWithSourceSpans(text).Text;
    }

    public (string Text, IReadOnlyList<SourceCharacterSpan> SourceSpans) NormalizeWithSourceSpans(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var characters = new List<MappedCharacter>(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character == '\r')
            {
                var start = index;
                var end = index + 1;
                if (end < text.Length && text[end] == '\n')
                {
                    end++;
                    index++;
                }

                characters.Add(new MappedCharacter('\n', new SourceCharacterSpan(start, end)));
                continue;
            }

            characters.Add(new MappedCharacter(character, new SourceCharacterSpan(index, index + 1)));
        }

        var withoutTrailingWhitespace = new List<MappedCharacter>(characters.Count);
        for (var index = 0; index < characters.Count;)
        {
            if (characters[index].Character is ' ' or '\t')
            {
                var end = index;
                while (end < characters.Count && characters[end].Character is ' ' or '\t')
                {
                    end++;
                }

                if (end < characters.Count && characters[end].Character == '\n')
                {
                    index = end;
                    continue;
                }
            }

            withoutTrailingWhitespace.Add(characters[index]);
            index++;
        }

        var collapsed = new List<MappedCharacter>(withoutTrailingWhitespace.Count);
        for (var index = 0; index < withoutTrailingWhitespace.Count;)
        {
            if (withoutTrailingWhitespace[index].Character != '\n')
            {
                collapsed.Add(withoutTrailingWhitespace[index++]);
                continue;
            }

            var end = index + 1;
            while (end < withoutTrailingWhitespace.Count && withoutTrailingWhitespace[end].Character == '\n')
            {
                end++;
            }

            if (end - index <= 2)
            {
                for (; index < end; index++)
                {
                    collapsed.Add(withoutTrailingWhitespace[index]);
                }
            }
            else
            {
                collapsed.Add(withoutTrailingWhitespace[index]);
                var lastNewline = withoutTrailingWhitespace[end - 1];
                collapsed.Add(new MappedCharacter('\n', lastNewline.Span));
                index = end;
            }
        }

        var first = 0;
        var last = collapsed.Count - 1;
        while (first <= last && char.IsWhiteSpace(collapsed[first].Character))
        {
            first++;
        }

        while (last >= first && char.IsWhiteSpace(collapsed[last].Character))
        {
            last--;
        }

        var result = collapsed.Skip(first).Take(last - first + 1).ToArray();
        return (
            new string(result.Select(static item => item.Character).ToArray()),
            result.Select(static item => item.Span).ToArray());
    }

    private readonly record struct MappedCharacter(char Character, SourceCharacterSpan Span);
}
