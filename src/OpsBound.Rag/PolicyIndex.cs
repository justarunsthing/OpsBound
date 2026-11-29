using Microsoft.EntityFrameworkCore;
using OpsBound.Contracts.Time;
using OpsBound.Persistence;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace OpsBound.Rag;

public sealed record PolicyCitation(Guid ChunkId, string FileName, int Ordinal, string Snippet);

public sealed class PolicyIndex(OpsBoundDbContext db, ITextEmbedder embedder, TimeProvider time)
{
    public const int DefaultTake = 3;

    public static string FindPoliciesDirectory(string start)
    {
        var dir = new DirectoryInfo(start);

        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "docs", "policies");

            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("docs/policies was not found.");
    }

    public async Task<int> IngestDirectoryAsync(string directory, CancellationToken cancellationToken)
    {
        var files = Directory.GetFiles(directory, "*.md").Order(StringComparer.Ordinal).ToArray();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        foreach (var file in files)
        {
            await IngestFileAsync(file, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return files.Length;
    }

    public async Task<IReadOnlyList<PolicyCitation>> SearchAsync(
        string question,
        int take,
        CancellationToken cancellationToken)
    {
        var limit = take < 1 ? DefaultTake : Math.Min(take, 20);
        var vector = new Vector(await embedder.EmbedAsync(question, cancellationToken));

        return await db.Chunks
            .AsNoTracking()
            .Where(chunk => chunk.Embedding != null)
            .OrderBy(chunk => chunk.Embedding!.CosineDistance(vector))
            .Take(limit)
            .Select(chunk => new PolicyCitation(chunk.Id, chunk.Document.FileName, chunk.Ordinal, chunk.Content))
            .ToListAsync(cancellationToken);
    }

    private async Task IngestFileAsync(string path, CancellationToken cancellationToken)
    {
        var markdown = await File.ReadAllTextAsync(path, cancellationToken);
        var chunks = PolicyChunker.Split(markdown);
        var fileName = Path.GetFileName(path);
        var document = await db.Documents
            .SingleOrDefaultAsync(item => item.FileName == fileName, cancellationToken);

        if (document is not null)
        {
            db.Documents.Remove(document);
        }

        document = new Document
        {
            Id = Guid.NewGuid(),
            FileName = fileName,
            Title = chunks.Count == 0 ? Path.GetFileNameWithoutExtension(path) : chunks[0].Heading,
            IngestedAt = BritishTime.Now(time),
        };

        db.Documents.Add(document);

        foreach (var chunk in chunks)
        {
            var embedding = await embedder.EmbedAsync(chunk.Content, cancellationToken);

            document.Chunks.Add(new Chunk
            {
                Id = Guid.NewGuid(),
                DocumentId = document.Id,
                Ordinal = chunk.Ordinal,
                Content = chunk.Content,
                Embedding = new Vector(embedding),
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
