using OpsBound.Rag;

namespace OpsBound.Tests;

public class PolicyChunkerTests
{
    [Fact]
    public void Heading_stays_with_its_section_and_the_next_heading_starts_a_new_chunk()
    {
        const string markdown =
            """
            # Collections

            Synthetic demo policy.

            ## How to chase

            Write a short chase email.

            The email is a draft.

            ## What not to do

            Do not write off a balance.
            """;

        var chunks = PolicyChunker.Split(markdown);

        Assert.Equal(3, chunks.Count);
        Assert.Equal([0, 1, 2], chunks.Select(chunk => chunk.Ordinal));
        Assert.Equal("Collections", chunks[0].Heading);
        Assert.Contains("Synthetic demo policy.", chunks[0].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("chase email", chunks[0].Content, StringComparison.Ordinal);
        Assert.Equal("How to chase", chunks[1].Heading);
        Assert.StartsWith("## How to chase", chunks[1].Content, StringComparison.Ordinal);
        Assert.Contains("The email is a draft.", chunks[1].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("write off", chunks[1].Content, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("What not to do", chunks[2].Heading);
    }

    [Fact]
    public void Each_policy_file_is_four_ordered_sections()
    {
        var policies = PolicyFiles();

        Assert.Equal(4, policies.Length);

        foreach (var path in policies)
        {
            var chunks = PolicyChunker.Split(File.ReadAllText(path));

            Assert.Equal(4, chunks.Count);
            Assert.Equal([0, 1, 2, 3], chunks.Select(chunk => chunk.Ordinal));
            Assert.All(chunks, chunk => Assert.StartsWith("#", chunk.Content, StringComparison.Ordinal));
        }

        var collections = PolicyChunker.Split(File.ReadAllText(policies.Single(path => path.EndsWith("collections.md", StringComparison.Ordinal))));

        Assert.Equal(
            ["Collections", "When an invoice is overdue", "How to chase", "What not to do"],
            collections.Select(chunk => chunk.Heading));
        Assert.Contains("INV-2001", collections[1].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("INV-2001", collections[2].Content, StringComparison.Ordinal);
    }

    private static string[] PolicyFiles()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            var policies = Path.Combine(dir.FullName, "docs", "policies");

            if (Directory.Exists(policies))
            {
                return Directory.GetFiles(policies, "*.md").Order(StringComparer.Ordinal).ToArray();
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("docs/policies was not found.");
    }
}
