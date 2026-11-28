namespace OpsBound.Publisher;

public abstract record PublisherCommand
{
    public sealed record Seed : PublisherCommand;

    public sealed record BurstPos(string Sku, int Qty, int Count, string StoreId) : PublisherCommand;

    public sealed record AdjustStock(string Sku, int QtyDelta, string StoreId, string Reason) : PublisherCommand;
}

public abstract record PublisherRequest
{
    public sealed record Idle : PublisherRequest;

    public sealed record Help : PublisherRequest;

    public sealed record Invalid(string Message) : PublisherRequest;

    public sealed record Ready(PublisherCommand Command) : PublisherRequest;
}

public static class PublisherCommands
{
    public const string DefaultStoreId = "STORE-01";

    public const string Usage =
        """
        dotnet run --project src/OpsBound.Publisher -- seed
        dotnet run --project src/OpsBound.Publisher -- burst-pos --sku SKU-100 --qty 2 [--count 1] [--store STORE-01]
        dotnet run --project src/OpsBound.Publisher -- adjust-stock --sku SKU-100 --qty 20 [--store STORE-01] [--reason adjust]
        """;

    public static PublisherRequest Parse(string[] args)
    {
        var tokens = args.Where(static arg => !string.IsNullOrWhiteSpace(arg)).ToArray();

        if (tokens.Length == 0)
        {
            return new PublisherRequest.Idle();
        }

        string? verb = null;
        var flags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < tokens.Length; index++)
        {
            var token = tokens[index];

            if (token is "--help" or "-h" or "help")
            {
                return new PublisherRequest.Help();
            }

            if (token.StartsWith("--", StringComparison.Ordinal))
            {
                var name = token[2..];
                string value;
                var equals = name.IndexOf('=', StringComparison.Ordinal);
                if (equals >= 0)
                {
                    value = name[(equals + 1)..];
                    name = name[..equals];
                }
                else
                {
                    if (index + 1 >= tokens.Length || tokens[index + 1].StartsWith("--", StringComparison.Ordinal))
                    {
                        return new PublisherRequest.Invalid($"--{name} needs a value.");
                    }

                    value = tokens[++index];
                }

                if (string.IsNullOrWhiteSpace(name))
                {
                    return new PublisherRequest.Invalid($"Unexpected argument '{token}'.");
                }

                flags[name] = value;

                continue;
            }

            if (verb is not null)
            {
                return new PublisherRequest.Invalid($"Unexpected argument '{token}'.");
            }

            verb = token;
        }

        if (verb is null)
        {
            return new PublisherRequest.Invalid("A command is required: seed, burst-pos, or adjust-stock.");
        }

        return verb switch
        {
            "seed" => ParseSeed(flags),
            "burst-pos" => ParseBurst(flags),
            "adjust-stock" => ParseAdjust(flags),
            _ => new PublisherRequest.Invalid($"Unknown command '{verb}'."),
        };
    }

    private static PublisherRequest ParseSeed(Dictionary<string, string> flags)
    {
        if (flags.Count > 0)
        {
            return new PublisherRequest.Invalid("seed does not take flags.");
        }

        return new PublisherRequest.Ready(new PublisherCommand.Seed());
    }

    private static PublisherRequest ParseBurst(Dictionary<string, string> flags)
    {
        if (!TryTake(flags, "sku", required: true, out var sku, out var error)
            || !TryTakeInt(flags, "qty", required: true, out var qty, out error)
            || !TryTakeInt(flags, "count", required: false, out var count, out error)
            || !TryTake(flags, "store", required: false, out var store, out error)
            || !NoExtras(flags, out error))
        {
            return new PublisherRequest.Invalid(error ?? "burst-pos could not be read.");
        }

        if (qty <= 0)
        {
            return new PublisherRequest.Invalid("--qty must be greater than zero.");
        }

        var burstCount = count == 0 ? 1 : count;

        if (burstCount <= 0)
        {
            return new PublisherRequest.Invalid("--count must be greater than zero.");
        }

        return new PublisherRequest.Ready(new PublisherCommand.BurstPos(
            sku!,
            qty,
            burstCount,
            string.IsNullOrWhiteSpace(store) ? DefaultStoreId : store));
    }

    private static PublisherRequest ParseAdjust(Dictionary<string, string> flags)
    {
        if (!TryTake(flags, "sku", required: true, out var sku, out var error)
            || !TryTakeInt(flags, "qty", required: true, out var qty, out error)
            || !TryTake(flags, "store", required: false, out var store, out error)
            || !TryTake(flags, "reason", required: false, out var reason, out error)
            || !NoExtras(flags, out error))
        {
            return new PublisherRequest.Invalid(error ?? "adjust-stock could not be read.");
        }

        if (qty == 0)
        {
            return new PublisherRequest.Invalid("--qty must not be zero.");
        }

        return new PublisherRequest.Ready(new PublisherCommand.AdjustStock(
            sku!,
            qty,
            string.IsNullOrWhiteSpace(store) ? DefaultStoreId : store,
            string.IsNullOrWhiteSpace(reason) ? "adjust" : reason));
    }

    private static bool TryTake(
        Dictionary<string, string> flags,
        string name,
        bool required,
        out string? value,
        out string? error)
    {
        value = null;
        error = null;

        if (!flags.Remove(name, out var raw))
        {
            if (required)
            {
                error = $"--{name} is required.";
                return false;
            }

            return true;
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            error = $"--{name} needs a value.";
            return false;
        }

        value = raw.Trim();

        return true;
    }

    private static bool TryTakeInt(
        Dictionary<string, string> flags,
        string name,
        bool required,
        out int value,
        out string? error)
    {
        value = 0;

        if (!TryTake(flags, name, required, out var raw, out error))
        {
            return false;
        }

        if (raw is null)
        {
            return true;
        }

        if (!int.TryParse(raw, out value))
        {
            error = $"--{name} must be an integer.";
            return false;
        }

        return true;
    }

    private static bool NoExtras(Dictionary<string, string> flags, out string? error)
    {
        if (flags.Count == 0)
        {
            error = null;
            return true;
        }

        error = $"Unknown flag '--{flags.Keys.First()}'.";

        return false;
    }
}
