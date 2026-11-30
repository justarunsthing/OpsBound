using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace OpsBound.Web.Gateway;

public sealed class ConsoleOperator(string? name)
{
    public string Name { get; } = string.IsNullOrWhiteSpace(name) ? "manager" : name.Trim();
}

public sealed class GatewayClient(HttpClient http)
{
    public const string HarbourQuestion = "Draft a chase email for the overdue Harbour Market invoice";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<ChatResult> ChatAsync(string message, CancellationToken cancellationToken)
    {
        return ReadAsync<ChatResult>(http.PostAsJsonAsync("chat", new { message }, Json, cancellationToken), cancellationToken);
    }

    public Task<List<ApprovalItem>> ApprovalsAsync(CancellationToken cancellationToken)
    {
        return ReadAsync<List<ApprovalItem>>(http.GetAsync("approvals", cancellationToken), cancellationToken);
    }

    public Task<ApprovalItem> DecideAsync(Guid id, string status, string decidedBy, CancellationToken cancellationToken)
    {
        return ReadAsync<ApprovalItem>(
            http.PostAsJsonAsync($"approvals/{id}", new { status, decidedBy }, Json, cancellationToken),
            cancellationToken);
    }

    public Task<List<ExceptionItem>> ExceptionsAsync(CancellationToken cancellationToken)
    {
        return ReadAsync<List<ExceptionItem>>(http.GetAsync("exceptions", cancellationToken), cancellationToken);
    }

    public Task<List<AuditItem>> AuditAsync(CancellationToken cancellationToken)
    {
        return ReadAsync<List<AuditItem>>(http.GetAsync("audit", cancellationToken), cancellationToken);
    }

    private static async Task<T> ReadAsync<T>(Task<HttpResponseMessage> request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await request;
        }
        catch (HttpRequestException exception)
        {
            throw new GatewayUnavailableException(exception);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                throw new GatewayRejectedException("This approval is already decided.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new GatewayRejectedException($"Gateway returned {(int)response.StatusCode}.");
            }

            var body = await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken);
            return body ?? throw new GatewayRejectedException("Gateway returned an empty body.");
        }
    }
}

public sealed class GatewayUnavailableException(Exception inner)
    : Exception("Gateway is not running at http://localhost:5092.", inner);

public sealed class GatewayRejectedException(string message) : Exception(message);
