using System.Text.Json;
using OpsBound.Contracts.Events;

namespace OpsBound.Projector;

public sealed class ProjectionException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public static class StockMovements
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static StockMovement Parse(string json)
    {
        EventEnvelope<JsonElement> envelope;

        try
        {
            envelope = JsonSerializer.Deserialize<EventEnvelope<JsonElement>>(json, JsonOptions)
                ?? throw new ProjectionException("Event envelope is empty.");
        }
        catch (JsonException exception)
        {
            throw new ProjectionException("Event envelope is not valid JSON.", exception);
        }

        if (string.IsNullOrWhiteSpace(envelope.Id))
        {
            throw new ProjectionException("Event id is required.");
        }

        var data = envelope.Data;
        var storeId = Required(data, "storeId");
        var sku = Required(data, "sku");

        var delta = envelope.Type switch
        {
            EventTypes.PosSale => SaleDelta(data),
            EventTypes.InventoryAdjusted => data.TryGetProperty("qtyDelta", out var qtyDelta) && qtyDelta.TryGetInt32(out var deltaValue)
                ? deltaValue
                : throw new ProjectionException("qtyDelta is required."),
            _ => throw new ProjectionException($"Unsupported event type '{envelope.Type}'."),
        };

        return new StockMovement(envelope.Id, storeId, sku, delta);
    }

    private static int SaleDelta(JsonElement data)
    {
        if (!data.TryGetProperty("qty", out var qtyProperty) || !qtyProperty.TryGetInt32(out var qty) || qty <= 0)
        {
            throw new ProjectionException("POS qty must be greater than zero.");
        }

        var lineType = Required(data, "lineType");

        return lineType switch
        {
            "sale" => -qty,
            "return" => qty,
            _ => throw new ProjectionException($"Unsupported line type '{lineType}'."),
        };
    }

    private static string Required(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String)
        {
            throw new ProjectionException($"{name} is required.");
        }

        var value = property.GetString();

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ProjectionException($"{name} is required.");
        }

        return value;
    }
}
