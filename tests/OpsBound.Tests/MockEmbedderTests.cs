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

        Assert.IsType<AzureOpenAiEmbedder>(embedder);
        Assert.Equal("text-embedding-3-small", EmbeddingOptions.Bind(configuration).Deployment);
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
