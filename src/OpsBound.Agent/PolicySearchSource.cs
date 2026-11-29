using OpsBound.Rag;

namespace OpsBound.Agent;

public sealed class PolicySearchSource(PolicyIndex index) : IPolicySource
{
    public async Task<IReadOnlyList<PolicyHit>> SearchAsync(string question, CancellationToken cancellationToken)
    {
        var hits = await index.SearchAsync(question, PolicyIndex.DefaultTake, cancellationToken);

        return hits.Select(hit => new PolicyHit(hit.ChunkId, hit.FileName, hit.Ordinal, hit.Snippet)).ToArray();
    }
}
