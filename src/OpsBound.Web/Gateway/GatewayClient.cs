using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace OpsBound.Web.Gateway;

public sealed class ConsoleOperator(string? name, string? role)
{
    public string Name { get; } = string.IsNullOrWhiteSpace(name) ? "manager" : name.Trim();

    public string Role { get; } = string.IsNullOrWhiteSpace(role) ? "Operator" : role.Trim();
}

public sealed class GatewayClient(HttpClient http)
{
    public const string HarbourQuestion = "Draft a chase email for the overdue Harbour Market invoice";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<ChatResult> ChatAsync(string message, CancellationToken cancellationToken)
    {
        return ReadAsync<ChatResult>(http.PostAsJsonAsync("api/chat", new { message }, Json, cancellationToken), cancellationToken);
    }

    public Task<List<ApprovalItem>> ApprovalsAsync(CancellationToken cancellationToken)
    {
        return ReadAsync<List<ApprovalItem>>(http.GetAsync("api/approvals", cancellationToken), cancellationToken);
    }

    public Task<ApprovalItem> DecideAsync(Guid id, string status, string decidedBy, CancellationToken cancellationToken)
    {
        return ReadAsync<ApprovalItem>(
            http.PostAsJsonAsync($"api/approvals/{id}", new { status, decidedBy }, Json, cancellationToken),
            cancellationToken);
    }

    public Task<List<ExceptionItem>> ExceptionsAsync(CancellationToken cancellationToken)
    {
        return ReadAsync<List<ExceptionItem>>(http.GetAsync("api/exceptions", cancellationToken), cancellationToken);
    }

    public Task<List<AuditItem>> AuditAsync(CancellationToken cancellationToken)
    {
        return ReadAsync<List<AuditItem>>(http.GetAsync("api/audit", cancellationToken), cancellationToken);
    }

    public Task<BurstResult> BurstAsync(CancellationToken cancellationToken)
    {
        return ReadAsync<BurstResult>(http.PostAsync("api/demo/burst", content: null, cancellationToken), cancellationToken);
    }

    public Task<OpsStatusResult> OpsStatusAsync(CancellationToken cancellationToken)
    {
        return ReadAsync<OpsStatusResult>(http.GetAsync("api/ops/status", cancellationToken), cancellationToken);
    }

    public Task<ReorderResult> ProposeReorderAsync(CancellationToken cancellationToken)
    {
        return ReadAsync<ReorderResult>(http.PostAsync("api/demo/reorder", content: null, cancellationToken), cancellationToken);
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
                var message = $"Gateway returned {(int)response.StatusCode}.";
                
                try
                {
                    var problem = await response.Content.ReadFromJsonAsync<GatewayError>(Json, cancellationToken);
                    
                    if (!string.IsNullOrWhiteSpace(problem?.Error))
                    {
                        message = problem.Error;
                    }
                    else if (!string.IsNullOrWhiteSpace(problem?.Detail))
                    {
                        message = problem.Detail;
                    }
                }
                catch (JsonException)
                {
                }

                throw new GatewayRejectedException(message);
            }

            var body = await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken);
            return body ?? throw new GatewayRejectedException("Gateway returned an empty body.");
        }
    }
}

public sealed class GatewayUnavailableException(Exception inner)
    : Exception("The ops API did not respond.", inner);

public sealed class GatewayRejectedException(string message) : Exception(message);
