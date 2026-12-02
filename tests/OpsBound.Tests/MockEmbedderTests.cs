using Microsoft.Extensions.Configuration;
using OpsBound.Rag;

namespace OpsBound.Tests;

public class MockEmbedderTests
{
    [Fact]
    public async Task Same_text_returns_the_same_vector()
    {
        var embedder = new MockEmbedder();
        const string text = "Ledger Street is on credit hold.";

        var first = await embedder.EmbedAsync(text);
        var second = await embedder.EmbedAsync(text);

        Assert.Equal(EmbeddingOptions.Dimensions, first.Length);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Shared_words_rank_closer_than_an_unrelated_section()
    {
        var embedder = new MockEmbedder();
        var question = await embedder.EmbedAsync("Which customer is on credit hold?");
        var credit = await embedder.EmbedAsync(
            "Ledger Street is on credit hold. Do not clear the hold because an invoice is small.");
        var returns = await embedder.EmbedAsync(
            "A beanie return of 1 refunds 18.00. A tote return of 1 refunds 12.00.");

        Assert.True(Dot(question, credit) > Dot(question, returns));
    }

    [Fact]
    public async Task Blank_text_is_rejected()
    {
        var embedder = new MockEmbedder();

        await Assert.ThrowsAsync<ArgumentException>(() => embedder.EmbedAsync("   "));
    }

    [Fact]
    public void Missing_azure_settings_select_the_mock()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();

        Assert.IsType<MockEmbedder>(EmbeddingOptions.CreateEmbedder(configuration));
    }

    [Fact]
    public void Azure_settings_select_the_azure_embedder_without_calling_it()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AzureOpenAI:Endpoint"] = "https://example.openai.azure.com/",
                ["AzureOpenAI:ApiKey"] = "test-key",
            })
            .Build();

        var embedder = EmbeddingOptions.CreateEmbedder(configuration);

        var fallback = Assert.IsType<FallbackTextEmbedder>(embedder);
        Assert.IsType<AzureOpenAiEmbedder>(fallback.Primary);
        Assert.IsType<MockEmbedder>(fallback.Fallback);
        Assert.Equal("text-embedding-3-small", EmbeddingOptions.Bind(configuration).Deployment);
    }

    [Fact]
    public async Task Azure_failure_uses_the_mock_and_does_not_call_azure_again()
    {
        var primary = new ScriptedEmbedder(_ => throw new InvalidOperationException("HTTP 404 (DeploymentNotFound)"));
        var fallback = new MockEmbedder();
        var embedder = new FallbackTextEmbedder(primary, fallback);

        var first = await embedder.EmbedAsync("Ledger Street is on credit hold.");
        var second = await embedder.EmbedAsync("Ledger Street is on credit hold.");

        Assert.True(embedder.UsingFallback);
        Assert.Equal(1, primary.Calls);
        Assert.Equal(EmbeddingOptions.Dimensions, first.Length);
        Assert.Equal(first, second);
        Assert.Equal(first, await fallback.EmbedAsync("Ledger Street is on credit hold."));
    }

    [Fact]
    public async Task Successful_azure_call_is_not_replaced()
    {
        var expected = await new MockEmbedder().EmbedAsync("from azure");
        var primary = new ScriptedEmbedder(_ => expected);
        var unused = new ScriptedEmbedder(_ => throw new InvalidOperationException("fallback should not run"));
        var embedder = new FallbackTextEmbedder(primary, unused);

        var vector = await embedder.EmbedAsync("from azure");

        Assert.False(embedder.UsingFallback);
        Assert.Equal(1, primary.Calls);
        Assert.Equal(0, unused.Calls);
        Assert.Equal(expected, vector);
    }

    [Fact]
    public async Task Cancellation_is_not_treated_as_an_azure_failure()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var primary = new ScriptedEmbedder(_ => throw new OperationCanceledException(cts.Token));
        var unused = new ScriptedEmbedder(_ => throw new InvalidOperationException("fallback should not run"));
        var embedder = new FallbackTextEmbedder(primary, unused);

        await Assert.ThrowsAsync<OperationCanceledException>(() => embedder.EmbedAsync("text", cts.Token));
        Assert.False(embedder.UsingFallback);
        Assert.Equal(0, unused.Calls);
    }

    [Fact]
    public async Task Hung_azure_call_uses_the_mock()
    {
        var primary = new WaitingEmbedder();
        var fallback = new MockEmbedder();
        var embedder = new FallbackTextEmbedder(primary, fallback, TimeSpan.FromMilliseconds(50));

        var vector = await embedder.EmbedAsync("Ledger Street is on credit hold.");

        Assert.True(embedder.UsingFallback);
        Assert.Equal(await fallback.EmbedAsync("Ledger Street is on credit hold."), vector);
    }

    private sealed class ScriptedEmbedder(Func<string, float[]> handler) : ITextEmbedder
    {
        public int Calls { get; private set; }

        public Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            return Task.FromResult(handler(text));
        }
    }

    private sealed class WaitingEmbedder : ITextEmbedder
    {
        public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("The Azure call should have been cancelled.");
        }
    }

    private static float Dot(float[] left, float[] right)
    {
        var sum = 0f;

        for (var i = 0; i < left.Length; i++)
        {
            sum += left[i] * right[i];
        }

        return sum;
    }
}
