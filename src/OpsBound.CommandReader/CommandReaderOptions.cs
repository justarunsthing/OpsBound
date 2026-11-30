using Microsoft.Extensions.Configuration;

namespace OpsBound.CommandReader;

public sealed class CommandReaderOptions
{
    public const string SectionName = "CommandReader";

    public const string DefaultGroupId = "opsbound-commands";

    public string GroupId { get; set; } = DefaultGroupId;

    public int MaxAttempts { get; set; } = 5;

    public static CommandReaderOptions Bind(IConfiguration configuration)
    {
        var options = new CommandReaderOptions();
        configuration.GetSection(SectionName).Bind(options);

        if (string.IsNullOrWhiteSpace(options.GroupId))
        {
            options.GroupId = DefaultGroupId;
        }

        if (options.MaxAttempts < 1)
        {
            options.MaxAttempts = 1;
        }

        return options;
    }
}
