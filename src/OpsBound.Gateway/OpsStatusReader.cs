using Confluent.Kafka;
using Confluent.Kafka.Admin;
using OpsBound.Contracts.Events;
using OpsBound.Contracts.Kafka;

namespace OpsBound.Gateway;

public sealed record TopicLag(string GroupId, string Topic, int Partition, long Lag);

public sealed record OpsStatusReport(IReadOnlyList<TopicLag> Groups, long DlqRecords, string? Error);

public sealed class OpsStatusReader(KafkaOptions kafka)
{
    private static readonly string[] Topics =
    [
        KafkaTopics.RetailPos,
        KafkaTopics.RetailInventory,
        KafkaTopics.OpsExceptions,
        KafkaTopics.OpsAgentCommands,
        KafkaTopics.OpsDlq,
    ];

    public async Task<OpsStatusReport> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var admin = new AdminClientBuilder(AdminConfig()).Build();
            var metadata = admin.GetMetadata(TimeSpan.FromSeconds(10));
            var partitions = Partitions(metadata);
            var endOffsets = await EndOffsetsAsync(admin, partitions);
            var groups = new List<TopicLag>();

            await AddGroupAsync(admin, groups, endOffsets, kafka.GroupId, [KafkaTopics.RetailPos, KafkaTopics.RetailInventory]);
            await AddGroupAsync(admin, groups, endOffsets, "opsbound-commands", [KafkaTopics.OpsAgentCommands]);

            var dlq = partitions
                .Where(partition => partition.Topic == KafkaTopics.OpsDlq)
                .Sum(partition => endOffsets.GetValueOrDefault(partition));

            return new OpsStatusReport(groups, dlq, null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new OpsStatusReport([], 0, exception.Message);
        }
    }

    private static async Task AddGroupAsync(
        IAdminClient admin,
        List<TopicLag> groups,
        Dictionary<TopicPartition, long> endOffsets,
        string groupId,
        IReadOnlyList<string> topics)
    {
        var watched = endOffsets.Keys.Where(partition => topics.Contains(partition.Topic, StringComparer.Ordinal)).ToList();

        if (watched.Count == 0)
        {
            return;
        }

        var described = await admin.ListConsumerGroupOffsetsAsync(new[]
        {
            new ConsumerGroupTopicPartitions(groupId, watched),
        });
        var report = described.Single();

        foreach (var partition in watched)
        {
            var committed = 0L;
            var match = report.Partitions.FirstOrDefault(item =>
                item.Topic == partition.Topic && item.Partition.Value == partition.Partition.Value);

            if (match is not null && !match.Offset.IsSpecial && match.Offset.Value > 0)
            {
                committed = match.Offset.Value;
            }

            var end = endOffsets.GetValueOrDefault(partition);
            groups.Add(new TopicLag(groupId, partition.Topic, partition.Partition.Value, Math.Max(0, end - committed)));
        }
    }

    private static async Task<Dictionary<TopicPartition, long>> EndOffsetsAsync(
        IAdminClient admin,
        IReadOnlyList<TopicPartition> partitions)
    {
        var specs = partitions
            .Select(partition => new TopicPartitionOffsetSpec { TopicPartition = partition, OffsetSpec = OffsetSpec.Latest() })
            .ToArray();
        var listed = await admin.ListOffsetsAsync(specs);
        var ends = new Dictionary<TopicPartition, long>();

        foreach (var info in listed.ResultInfos)
        {
            var row = info.TopicPartitionOffsetError;

            if (!row.Error.IsError && !row.Offset.IsSpecial && row.Offset.Value >= 0)
            {
                ends[new TopicPartition(row.Topic, row.Partition)] = row.Offset.Value;
            }
        }

        return ends;
    }

    private static List<TopicPartition> Partitions(Metadata metadata)
    {
        var partitions = new List<TopicPartition>();

        foreach (var name in Topics)
        {
            var topic = metadata.Topics.SingleOrDefault(item => item.Topic == name);

            if (topic is null || topic.Error.IsError)
            {
                continue;
            }

            foreach (var partition in topic.Partitions)
            {
                partitions.Add(new TopicPartition(name, partition.PartitionId));
            }
        }

        return partitions;
    }

    private AdminClientConfig AdminConfig()
    {
        var config = new AdminClientConfig
        {
            BootstrapServers = kafka.BootstrapServers,
            SecurityProtocol = Enum.Parse<SecurityProtocol>(kafka.SecurityProtocol),
        };

        if (!string.IsNullOrWhiteSpace(kafka.SaslMechanism))
        {
            config.SaslMechanism = Enum.Parse<SaslMechanism>(kafka.SaslMechanism);
        }

        if (!string.IsNullOrWhiteSpace(kafka.SaslUsername))
        {
            config.SaslUsername = kafka.SaslUsername;
        }

        if (!string.IsNullOrWhiteSpace(kafka.SaslPassword))
        {
            config.SaslPassword = kafka.SaslPassword;
        }

        return config;
    }
}
