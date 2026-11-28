using System.Collections.Concurrent;
using System.Globalization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Options;

namespace HabitLoop.AnalyticsService.Storage;

/// <summary>
/// One DynamoDB item: partition key, sort key, and flat string/number attributes. Complex values (a schedule) are
/// stored as JSON strings. Keys always start with <c>USER#</c>, <c>COMMUNITY#</c> or <c>EVENT#</c>
/// (docs/contracts/database.md).
/// </summary>
public sealed class StoreItem
{
    public required string Pk { get; init; }
    public required string Sk { get; init; }
    public Dictionary<string, string> Strings { get; init; } = new();
    public Dictionary<string, decimal> Numbers { get; init; } = new();

    /// <summary>Version of the event that wrote it (<c>occurredAt</c> in UTC ticks); used by <c>PutIfNewer</c>.</summary>
    public const string VersionAttribute = "v";

    /// <summary>Optimistic-concurrency counter for items changed by read-modify-write.</summary>
    public const string RevisionAttribute = "rev";

    /// <summary>DynamoDB TTL attribute (epoch seconds).</summary>
    public const string TtlAttribute = "ttl";

    public string? S(string name) => Strings.GetValueOrDefault(name);
    public decimal? N(string name) => Numbers.TryGetValue(name, out var value) ? value : null;

    public StoreItem Clone() => new() { Pk = Pk, Sk = Sk, Strings = new(Strings), Numbers = new(Numbers) };
}

/// <summary>
/// The few DynamoDB operations Analytics needs. Every write is conditional, so handlers can run twice, run
/// out of order, or run on several ECS tasks at once without corrupting data.
/// </summary>
public interface IAnalyticsStore
{
    Task<StoreItem?> GetAsync(string pk, string sk, CancellationToken ct);

    /// <summary>All items in a partition whose sort key starts with <paramref name="skPrefix"/>, in sort-key order.</summary>
    Task<IReadOnlyList<StoreItem>> QueryAsync(string pk, string skPrefix, CancellationToken ct);

    /// <summary>Writes unless an item with the same or a newer <c>v</c> exists (older/duplicate events lose). True if written.</summary>
    Task<bool> PutIfNewerAsync(StoreItem item, CancellationToken ct);

    /// <summary>
    /// Read-modify-write guard: writes only if the stored <c>rev</c> still equals <paramref name="expectedRevision"/>
    /// (null = the item must not exist yet). The stored item gets rev + 1. True if written.
    /// </summary>
    Task<bool> PutIfRevisionAsync(StoreItem item, decimal? expectedRevision, CancellationToken ct);

    /// <summary>Writes only if no item with this key exists. True if written.</summary>
    Task<bool> PutIfAbsentAsync(StoreItem item, CancellationToken ct);

    /// <summary>For <c>/health/ready</c>: can we reach the table?</summary>
    Task<bool> IsReadyAsync(CancellationToken ct);
}

/// <summary>Settings from the <c>DynamoDb</c> config section.</summary>
public sealed class DynamoDbOptions
{
    public const string SectionName = "DynamoDb";

    /// <summary><c>DynamoDb</c> (default) or <c>InMemory</c> (tests, or running without DynamoDB Local).</summary>
    public string Mode { get; set; } = "DynamoDb";

    public string TableName { get; set; } = "habitloop-analytics";

    /// <summary>DynamoDB Local URL (<c>http://dynamodb-local:8000</c>). Empty on AWS (the SDK uses the region + task role).</summary>
    public string ServiceUrl { get; set; } = string.Empty;

    /// <summary>Create the table at startup if it's missing. True locally; on AWS the table is created in the console.</summary>
    public bool CreateTableOnStartup { get; set; }
}

public sealed class DynamoDbAnalyticsStore(IAmazonDynamoDB dynamo, IOptions<DynamoDbOptions> options) : IAnalyticsStore
{
    private string Table => options.Value.TableName;

    public async Task<StoreItem?> GetAsync(string pk, string sk, CancellationToken ct)
    {
        var response = await dynamo.GetItemAsync(new GetItemRequest
        {
            TableName = Table,
            Key = Key(pk, sk),
            ConsistentRead = true,
        }, ct);
        return response.Item is { Count: > 0 } item ? FromAttributes(item) : null;
    }

    public async Task<IReadOnlyList<StoreItem>> QueryAsync(string pk, string skPrefix, CancellationToken ct)
    {
        var items = new List<StoreItem>();
        var values = new Dictionary<string, AttributeValue> { [":pk"] = new() { S = pk } };
        if (skPrefix.Length > 0)
            values[":prefix"] = new() { S = skPrefix };
        var condition = skPrefix.Length > 0 ? "pk = :pk AND begins_with(sk, :prefix)" : "pk = :pk";
        Dictionary<string, AttributeValue>? startKey = null;
        do
        {
            var response = await dynamo.QueryAsync(new QueryRequest
            {
                TableName = Table,
                KeyConditionExpression = condition,
                ExpressionAttributeValues = values,
                ExclusiveStartKey = startKey,
                ConsistentRead = true,
            }, ct);
            items.AddRange((response.Items ?? []).Select(FromAttributes));
            startKey = response.LastEvaluatedKey is { Count: > 0 } last ? last : null;
        } while (startKey is not null);
        return items;
    }

    public Task<bool> PutIfNewerAsync(StoreItem item, CancellationToken ct) =>
        ConditionalPutAsync(item, "attribute_not_exists(pk) OR #v < :v", new() { ["#v"] = StoreItem.VersionAttribute },
            new() { [":v"] = Number(item.N(StoreItem.VersionAttribute) ?? throw new ArgumentException("Item has no version.")) }, ct);

    public Task<bool> PutIfRevisionAsync(StoreItem item, decimal? expectedRevision, CancellationToken ct)
    {
        var toWrite = item.Clone();
        toWrite.Numbers[StoreItem.RevisionAttribute] = (expectedRevision ?? 0) + 1;
        return expectedRevision is { } rev
            ? ConditionalPutAsync(toWrite, "#rev = :rev", new() { ["#rev"] = StoreItem.RevisionAttribute },
                new() { [":rev"] = Number(rev) }, ct)
            : ConditionalPutAsync(toWrite, "attribute_not_exists(pk)", null, null, ct);
    }

    public Task<bool> PutIfAbsentAsync(StoreItem item, CancellationToken ct) =>
        ConditionalPutAsync(item, "attribute_not_exists(pk)", null, null, ct);

    public async Task<bool> IsReadyAsync(CancellationToken ct)
    {
        var table = await dynamo.DescribeTableAsync(Table, ct);
        return table.Table.TableStatus == TableStatus.ACTIVE;
    }

    private async Task<bool> ConditionalPutAsync(StoreItem item, string condition, Dictionary<string, string>? names,
        Dictionary<string, AttributeValue>? values, CancellationToken ct)
    {
        try
        {
            await dynamo.PutItemAsync(new PutItemRequest
            {
                TableName = Table,
                Item = ToAttributes(item),
                ConditionExpression = condition,
                ExpressionAttributeNames = names,
                ExpressionAttributeValues = values,
            }, ct);
            return true;
        }
        catch (ConditionalCheckFailedException)
        {
            return false;
        }
    }

    private static Dictionary<string, AttributeValue> Key(string pk, string sk) => new()
    {
        ["pk"] = new AttributeValue { S = pk },
        ["sk"] = new AttributeValue { S = sk },
    };

    private static AttributeValue Number(decimal value) => new() { N = value.ToString(CultureInfo.InvariantCulture) };

    private static Dictionary<string, AttributeValue> ToAttributes(StoreItem item)
    {
        var attributes = Key(item.Pk, item.Sk);
        foreach (var (name, value) in item.Strings)
            attributes[name] = new AttributeValue { S = value };
        foreach (var (name, value) in item.Numbers)
            attributes[name] = Number(value);
        return attributes;
    }

    private static StoreItem FromAttributes(Dictionary<string, AttributeValue> attributes)
    {
        var item = new StoreItem { Pk = attributes["pk"].S, Sk = attributes["sk"].S };
        foreach (var (name, value) in attributes)
        {
            if (name is "pk" or "sk")
                continue;
            if (value.S is not null)
                item.Strings[name] = value.S;
            else if (value.N is not null)
                item.Numbers[name] = decimal.Parse(value.N, CultureInfo.InvariantCulture);
        }
        return item;
    }
}

/// <summary>
/// Same behaviour as DynamoDB for the operations above (ordinal sort-key order, the same conditions), kept in
/// memory. Used by tests and by <c>DynamoDb__Mode=InMemory</c> (e.g. a quick run without DynamoDB Local).
/// </summary>
public sealed class InMemoryAnalyticsStore : IAnalyticsStore
{
    private readonly ConcurrentDictionary<(string Pk, string Sk), StoreItem> _items = new();
    private readonly Lock _writeLock = new();

    public int Count => _items.Count;

    public Task<StoreItem?> GetAsync(string pk, string sk, CancellationToken ct) =>
        Task.FromResult(_items.TryGetValue((pk, sk), out var item) ? item.Clone() : null);

    public Task<IReadOnlyList<StoreItem>> QueryAsync(string pk, string skPrefix, CancellationToken ct)
    {
        IReadOnlyList<StoreItem> result = _items.Values
            .Where(i => i.Pk == pk && i.Sk.StartsWith(skPrefix, StringComparison.Ordinal))
            .OrderBy(i => i.Sk, StringComparer.Ordinal)
            .Select(i => i.Clone())
            .ToList();
        return Task.FromResult(result);
    }

    public Task<bool> PutIfNewerAsync(StoreItem item, CancellationToken ct)
    {
        var version = item.N(StoreItem.VersionAttribute) ?? throw new ArgumentException("Item has no version.");
        return Task.FromResult(Write(item, existing => existing is null || existing.N(StoreItem.VersionAttribute) < version));
    }

    public Task<bool> PutIfRevisionAsync(StoreItem item, decimal? expectedRevision, CancellationToken ct)
    {
        var toWrite = item.Clone();
        toWrite.Numbers[StoreItem.RevisionAttribute] = (expectedRevision ?? 0) + 1;
        return Task.FromResult(Write(toWrite, existing => expectedRevision is { } rev
            ? existing is not null && existing.N(StoreItem.RevisionAttribute) == rev
            : existing is null));
    }

    public Task<bool> PutIfAbsentAsync(StoreItem item, CancellationToken ct) =>
        Task.FromResult(Write(item, existing => existing is null));

    public Task<bool> IsReadyAsync(CancellationToken ct) => Task.FromResult(true);

    private bool Write(StoreItem item, Func<StoreItem?, bool> condition)
    {
        lock (_writeLock)
        {
            _items.TryGetValue((item.Pk, item.Sk), out var existing);
            if (!condition(existing))
                return false;
            _items[(item.Pk, item.Sk)] = item.Clone();
            return true;
        }
    }
}
