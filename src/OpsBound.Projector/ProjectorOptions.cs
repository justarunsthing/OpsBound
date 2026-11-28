using Microsoft.Extensions.Configuration;

namespace OpsBound.Projector;

public sealed class ProjectorOptions
{
    public const string SectionName = "Projector";

    public const int DefaultLowStockThreshold = 10;

    public const int DefaultMaxAttempts = 5;

    public int LowStockThreshold { get; set; } = DefaultLowStockThreshold;

    public int MaxAttempts { get; set; } = DefaultMaxAttempts;

    public static ProjectorOptions Bind(IConfiguration configuration)
    {
        var options = new ProjectorOptions();
        configuration.GetSection(SectionName).Bind(options);

        if (options.LowStockThreshold < 0)
        {
            throw new InvalidOperationException("Projector:LowStockThreshold must be zero or greater.");
        }

        if (options.MaxAttempts < 1)
        {
            throw new InvalidOperationException("Projector:MaxAttempts must be at least 1.");
        }

        return options;
    }
}
