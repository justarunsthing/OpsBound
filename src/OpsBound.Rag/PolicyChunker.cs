namespace OpsBound.Rag;

public sealed record PolicyChunk(int Ordinal, string Heading, string Content);

public static class PolicyChunker
{
    public static IReadOnlyList<PolicyChunk> Split(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return [];
        }

        var lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var sections = new List<List<string>>();
        List<string>? current = null;

        foreach (var line in lines)
        {
            if (IsHeading(line) || current is null)
            {
                current = [];
                sections.Add(current);
            }

            current.Add(line);
        }

        var chunks = new List<PolicyChunk>();

        foreach (var section in sections)
        {
            var content = string.Join('\n', section).Trim();

            if (content.Length == 0)
            {
                continue;
            }

            chunks.Add(new PolicyChunk(chunks.Count, HeadingOf(section[0]), content));
        }

        return chunks;
    }

    private static bool IsHeading(string line)
    {
        var marks = 0;

        while (marks < line.Length && line[marks] == '#')
        {
            marks++;
        }

        return marks is >= 1 and <= 6 && marks < line.Length && line[marks] == ' ';
    }

    private static string HeadingOf(string line)
    {
        if (!IsHeading(line))
        {
            return "";
        }

        var marks = 0;

        while (line[marks] == '#')
        {
            marks++;
        }

        return line[(marks + 1)..].Trim();
    }
}
