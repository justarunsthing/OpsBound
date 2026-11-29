using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpsBound.Agent;

public sealed partial class MockChatModel : IChatModel
{
    public const string GoldenQuestion = "Draft a chase email for the overdue Harbour Market invoice";

    public const string GoldenCustomerId = "CUST-1001";

    public const string GoldenInvoiceNumber = "INV-2001";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<string> CompleteAsync(
        string userMessage,
        Func<ChatToolCall, CancellationToken, Task<string>> invokeTool,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invokeTool);

        if (!string.Equals(userMessage.Trim(), GoldenQuestion, StringComparison.Ordinal))
        {
            return "This mock model only drafts a chase for the overdue Harbour Market invoice.";
        }

        var searchJson = await invokeTool(
            new ChatToolCall("SearchPolicies", new Dictionary<string, string?> { ["question"] = userMessage }),
            cancellationToken);
        var hits = JsonSerializer.Deserialize<List<PolicyHit>>(searchJson, Json) ?? [];
        var files = hits.Select(hit => hit.FileName).Distinct(StringComparer.Ordinal).ToArray();
        var citation = files.Length == 0 ? "none" : string.Join(", ", files);
        var invoice = FindCollectionsInvoice(hits);

        if (invoice is null && files.Contains("collections.md", StringComparer.Ordinal))
        {
            invoice = (GoldenCustomerId, GoldenInvoiceNumber);
        }

        if (invoice is null)
        {
            return $"No overdue invoice was named in the citations. Citation: {citation}.";
        }

        await invokeTool(
            new ChatToolCall("DraftCollectionsEmail", new Dictionary<string, string?>
            {
                ["customerId"] = invoice.Value.CustomerId,
                ["invoiceNumber"] = invoice.Value.InvoiceNumber,
            }),
            cancellationToken);

        return $"Draft chase for {invoice.Value.CustomerId}, invoice {invoice.Value.InvoiceNumber}, is waiting for approval. Citation: {citation}.";
    }

    private static (string CustomerId, string InvoiceNumber)? FindCollectionsInvoice(IReadOnlyList<PolicyHit> hits)
    {
        foreach (var hit in hits.Where(hit => hit.FileName == "collections.md"))
        {
            var customer = CustomerPattern().Match(hit.Snippet);
            var invoice = InvoicePattern().Match(hit.Snippet);

            if (customer.Success && invoice.Success)
            {
                return (customer.Value, invoice.Value);
            }
        }

        return null;
    }

    [GeneratedRegex(@"CUST-\d+", RegexOptions.CultureInvariant)]
    private static partial Regex CustomerPattern();

    [GeneratedRegex(@"INV-\d+", RegexOptions.CultureInvariant)]
    private static partial Regex InvoicePattern();
}
