using System.Text.Json;
using OpsBound.Agent;

namespace OpsBound.Tests;

public class MockChatEvalTests
{
    public static IEnumerable<object[]> Questions()
    {
        yield return [MockChatModel.GoldenQuestion, true];
        yield return ["Which customer is on credit hold?", false];
        yield return ["When should we reorder SKU-100?", false];
        yield return ["What is the returns policy?", false];
        yield return ["Hello", false];
    }

    [Theory]
    [MemberData(nameof(Questions))]
    public async Task The_mock_model_drafts_only_the_golden_question(string question, bool drafts)
    {
        var model = new MockChatModel();
        var calls = new List<string>();
        var reply = await model.CompleteAsync(question, (call, _) =>
        {
            calls.Add(call.Name);
            var body = call.Name == "SearchPolicies"
                ? JsonSerializer.Serialize(new[]
                {
                    new PolicyHit(Guid.NewGuid(), "collections.md", 1, "Harbour Market CUST-1001 invoice INV-2001 is overdue."),
                })
                : """{"approvalId":"00000000-0000-0000-0000-000000000001","status":"Pending","type":"DraftCollectionsEmail"}""";

            return Task.FromResult(body);
        }, CancellationToken.None);

        if (drafts)
        {
            Assert.Equal(["SearchPolicies", "DraftCollectionsEmail"], calls);
            Assert.Contains("Citation:", reply, StringComparison.Ordinal);
            Assert.Contains("CUST-1001", reply, StringComparison.Ordinal);
        }
        else
        {
            Assert.Empty(calls);
            Assert.Contains("only drafts a chase", reply, StringComparison.Ordinal);
        }
    }
}
