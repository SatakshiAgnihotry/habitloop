using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace HabitLoop.AnalyticsService.Storage;

/// <summary>
/// Local only (<c>DynamoDb__CreateTableOnStartup=true</c>): creates the table in DynamoDB Local if it's missing,
/// with the same key schema and TTL attribute as the console setup on AWS. Retries while DynamoDB Local starts.
/// </summary>
public static class TableSetup
{
    public static async Task EnsureTableAsync(this WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<DynamoDbOptions>>().Value;
        if (!options.CreateTableOnStartup || !options.Mode.Equals("DynamoDb", StringComparison.OrdinalIgnoreCase))
            return;

        var dynamo = app.Services.GetRequiredService<IAmazonDynamoDB>();
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(TableSetup));

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await CreateIfMissingAsync(dynamo, options.TableName, logger);
                return;
            }
            catch (Exception ex) when (attempt < 10)
            {
                logger.LogWarning("DynamoDB not reachable yet (attempt {Attempt}): {Error}", attempt, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(3));
            }
        }
    }

    private static async Task CreateIfMissingAsync(IAmazonDynamoDB dynamo, string table, ILogger logger)
    {
        try
        {
            await dynamo.DescribeTableAsync(table);
            logger.LogInformation("DynamoDB table {Table} exists", table);
            return;
        }
        catch (ResourceNotFoundException)
        {
        }

        await dynamo.CreateTableAsync(new CreateTableRequest
        {
            TableName = table,
            BillingMode = BillingMode.PAY_PER_REQUEST,
            AttributeDefinitions =
            [
                new AttributeDefinition("pk", ScalarAttributeType.S),
                new AttributeDefinition("sk", ScalarAttributeType.S),
            ],
            KeySchema =
            [
                new KeySchemaElement("pk", KeyType.HASH),
                new KeySchemaElement("sk", KeyType.RANGE),
            ],
        });
        await dynamo.UpdateTimeToLiveAsync(new UpdateTimeToLiveRequest
        {
            TableName = table,
            TimeToLiveSpecification = new TimeToLiveSpecification { AttributeName = StoreItem.TtlAttribute, Enabled = true },
        });
        logger.LogInformation("DynamoDB table {Table} created", table);
    }
}

/// <summary><c>/health/ready</c>: the table is reachable.</summary>
public sealed class AnalyticsStoreHealthCheck(IAnalyticsStore store) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await store.IsReadyAsync(cancellationToken)
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("Table not active.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("DynamoDB not reachable.", ex);
        }
    }
}
