# Axiotypic.Cosmos.ChangeFeed

Process the change feed of an Azure Cosmos DB container in a .NET host. The library runs the Cosmos SDK's change feed
processor as a hosted service and passes your code one item at a time. It retries transient failures. An item that can
never be processed is saved in a quarantine container, so that it does not block the items after it.

## Process a container

Create three separate containers in the same database. The library does not create them.

| Container | Partition key path | Holds |
| --- | --- | --- |
| Source | A single path with string values | The items to process |
| Leases | `/id` | The position in the feed, for one or more processors |
| Quarantine | `/partition` | The items that could not be processed |

Implement `IChangeFeedItemProcessor`. It gets each document as raw JSON, so one malformed document
cannot stop a whole batch from being read.

```csharp
using System.Text.Json;
using Axiotypic.Cosmos.ChangeFeed;

public sealed class OrderIndexer(ISearchIndex index) : IChangeFeedItemProcessor
{
    public async ValueTask ProcessAsync(ChangeFeedItem item, CancellationToken cancellationToken)
    {
        var order = item.Deserialize<Order>(JsonSerializerOptions.Web);

        await index.SaveAsync(order, cancellationToken);
    }
}
```

Register a `CosmosClient` and the processor. A processor runs only if `Enabled` is `true`.

```csharp
builder.Services.AddSingleton(new CosmosClient(endpoint, credential));

builder.Services.AddCosmosChangeFeedProcessor<OrderIndexer>("orders-search", options =>
{
    options.Enabled = true;
    options.DatabaseName = "shop";
    options.SourceContainerName = "orders";
    options.LeaseContainerName = "orders-leases";
    options.QuarantineContainerName = "orders-quarantine";
    options.StartFromBeginning = true;
});

builder.Services.AddHealthChecks()
    .AddCosmosChangeFeedContainers("orders-search-containers", "orders-search");
```

`Deserialize` takes the settings of the serializer in one of three ways. Choose them to match the names in your documents:

```csharp
var web = item.Deserialize<Order>(JsonSerializerOptions.Web); // Matches "id" and "Id" to Id.
var standard = item.Deserialize<Order>(); // Matches only "Id" to Id, and ignores "id".
var generated = item.Deserialize(OrderJsonContext.Default.Order); // Works with trimming and Native AOT.
```

```fsharp
let web = item.Deserialize<Order> JsonSerializerOptions.Web
let standard = item.Deserialize<Order>()
```

Use these methods and not `item.Document.Deserialize`, whose `JsonException` is treated as transient. The feed would then
deliver a malformed document again and again.

The client can use any serializer. The library reads the feed and writes quarantine records with
its own. If you registered the client with a service key, [set `CosmosClientServiceKey`](#choose-a-client).

The processor is a scoped service with a new scope for each batch, so it can use other scoped
services. To run several processors, call `AddCosmosChangeFeedProcessor` again with other names.

The host reads the options once, when it starts. The processor and its health check then keep using them, so restart the
host to apply a change, such as a new value of `Enabled` from a configuration reload.

If a processor cannot start, for example because its lease container is missing, the host stops. That is
the .NET default, which `HostOptions.BackgroundServiceExceptionBehavior` changes.

### Choose a client

`CosmosClientServiceKey` is the dependency injection key of a registered `CosmosClient`. It is not the key of a Cosmos DB
account, so never put a credential in it. Leave it `null` to use the client registered without a key.

```csharp
builder.Services.AddKeyedSingleton("orders-client", new CosmosClient(endpoint, credential));

builder.Services.AddCosmosChangeFeedProcessor<OrderIndexer>("orders-search", options =>
{
    options.CosmosClientServiceKey = "orders-client";
    // The other settings
});
```

The key can be any object. One from configuration is a string, so register the client with an equal string.

### Choose a batch size

`MaxItemsPerBatch` is the number of items to ask for in each batch. It must be at least 1. Leave it `null` to use the
Cosmos SDK's default. The SDK passes it to the server as a hint, so a batch can have fewer items or more. For example,
the items that one transaction changed always arrive together.

Your processor still gets one item at a time. The size matters because a batch is the unit of progress: the feed delivers
all of it again if one item keeps failing transiently, and a new scope is created for each batch.

### Change names from version 0.28.0

Two properties have new names. The old ones still work, with a compiler warning.

| Up to version 0.28.0 | Later versions |
| --- | --- |
| `ChangeFeedHostOptions.CosmosClientKey` | `ChangeFeedHostOptions.CosmosClientServiceKey` |
| `ChangeFeedProcessingAttempt.At` | `ChangeFeedProcessingAttempt.FailedAt` |

`CosmosClientKey` and `CosmosClientServiceKey` have separate values. The processor uses the old one only if the new one
is `null`, and setting one does not change what you read from the other.

Change the client's key in configuration too, such as in `appsettings.json` and environment variables. The compiler
cannot warn you about the old name there.

```json
{
  "OrdersFeed": {
    "CosmosClientServiceKey": "orders-client"
  }
}
```

If the old and the new name are both set, they must have the same key. Otherwise an enabled processor does not start,
because it could use the wrong client. So change the name in every source of configuration together.

`FailedAt` is a required property. Code that creates a `ChangeFeedProcessingAttempt` must set it in place of `At`, or it
does not compile. Quarantine records still store the time as `at`, so you need not change any that are saved.

## Delivery

- **At least once.** An item can arrive again after a failure, a restart or a change of lease owner.
  Make processing idempotent.
- **In order for each partition key value.** Items from different partitions arrive in any order.
- **Sometimes by two instances at once.** When a lease moves to another instance, the old one can take up to about 17
  seconds to find out. Until then both can process the same items, and the old one can finish an earlier version of an
  item after the new one has processed a later version. If that matters, compare versions before you write.
- **Latest version only.** If an item changes twice before it is read, only the second version
  arrives. Deleted and expired items do not arrive at all.

## Failures

| Failure | What happens |
| --- | --- |
| Transient | The item is attempted up to `MaxAttempts` times (5). The delays between attempts are random, up to `RetryDelay` (1 second) at first and doubling to `MaxRetryDelay` (30 seconds). If the item still fails, the feed delivers the whole batch again, usually within 15 seconds. |
| Permanent | The item is stored in the quarantine container, then skipped. |
| An `AggregateException` with one or more causes, all permanent | The default classifier treats it as permanent. The item is quarantined. |
| An empty `AggregateException` or one with any transient or unknown cause | The default classifier treats it as transient. The item is retried. |
| A document without a usable `id` | It is stored in the quarantine container without an attempt to process it. |
| The quarantine record cannot be stored | The feed delivers the whole batch again. |

Throw `ChangeFeedItemException.Permanent` or `ChangeFeedItemException.Transient` to say which kind a failure is.
`ChangeFeedItem.Deserialize` throws a permanent failure for a document that does not fit the type: one that causes
a `JsonException`, or that has no type discriminator where the type needs one. Anything else that a constructor or
converter throws is left as it is, because it can be temporary or a mistake in the type.

`ChangeFeedFailureClassifier` follows ordinary wrappers to their inner exception. It honors a `ChangeFeedItemException`
even when that exception wraps an aggregate. It treats a `CosmosException` with status 400, 413 or 415 as permanent.
It retries unknown failures, including a `JsonException`, which can come from the response of a system that you call.

The aggregate rules in the table apply at every level, including inside a wrapper. Up to version 0.27.0, the default
classifier checked only the first cause. If an aggregate contains a permanent failure and a timeout, the processor now
retries the item in either order. An empty nested aggregate also makes the whole failure transient.

To use a different policy, register an `IChangeFeedFailureClassifier` as a singleton. For example, to retry every
`AggregateException` that `orders-search` throws directly, register a classifier with the processor name as its key.

```csharp
builder.Services.AddKeyedSingleton<IChangeFeedFailureClassifier, OrderFailureClassifier>("orders-search");

public sealed class OrderFailureClassifier : ChangeFeedFailureClassifier
{
    public override ChangeFeedItemFailureKind Classify(Exception exception)
    {
        return exception is AggregateException
            ? ChangeFeedItemFailureKind.Transient
            : base.Classify(exception);
    }
}
```

Use `builder.Services.AddSingleton<IChangeFeedFailureClassifier, OrderFailureClassifier>()` to apply the policy to
every processor without its own classifier.

A transient failure that lasts holds up the items after it. Alert on `batches.failed` and `estimated_pending_items`.

## Quarantine records

A record holds the source document, where it came from, the reason and each failed attempt. This example
leaves out the properties that Cosmos adds to every document, such as `_etag`, from `document`.

```json
{
  "id": "orders-search-83d34f5108693e8375c17ddd0b957de923425b4a14ccce55061c0448c9cdcfff",
  "partition": "customer-1",
  "_t": "change_feed.quarantined",
  "processor": "orders-search",
  "processor_version": "1",
  "source": {
    "database": "shop",
    "container": "orders",
    "partition": "customer-1",
    "id": "order-1",
    "etag": "\"etag-1\"",
    "ts": "2026-08-01T10:00:00+00:00",
    "document_type": null,
    "document_version": null,
    "lease_token": "0"
  },
  "reason": "The order has no total.",
  "first_failure": "2026-08-01T10:00:05+00:00",
  "last_failure": "2026-08-01T10:00:05+00:00",
  "quarantined": "2026-08-01T10:00:05+00:00",
  "attempts": [
    {
      "attempt": 1,
      "at": "2026-08-01T10:00:05+00:00",
      "kind": "permanent",
      "error_type": "Axiotypic.Cosmos.ChangeFeed.ChangeFeedItemException",
      "error": "The order has no total."
    }
  ],
  "document": { "id": "order-1", "partition": "customer-1" },
  "document_sha256": "03af051475064de4f135f271266a54521727f9640f57b2a3def4554bd65ad234",
  "ttl": -1
}
```

- `id` depends on the processor name, the source `id` and the ETag. An item that is delivered again
  keeps its first record, and a new version of the item gets a record of its own.
- `partition` is the partition key value of the source document, or `_unknown` if it is missing or is not a string.
- `document_type` and `document_version` come from the source document's `_t` and `v` properties, if
  it has them. The type is cut to 1,024 characters.
- `document` is left out if it is larger than `MaxQuarantinedDocumentBytes` (64 KiB), or if it would
  make the record larger (2 MB) or more deeply nested (128 levels) than Cosmos accepts. The record then
  has `"document_truncated": true`.
- `document_sha256` is the hash of the source document as it was delivered, without the `_lsn` property
  that the change feed adds.
- `ttl` is `-1`, which keeps the record until you delete it, even if the container has a positive `DefaultTimeToLive`.

Records contain the source data and the messages of the exceptions that your code threw, so protect the container
as you would the source. To expire them, set `QuarantineTimeToLive` and give the container a `DefaultTimeToLive`,
where `-1` leaves other items in place.

To store records elsewhere, register an `IChangeFeedQuarantineStore` as a keyed singleton whose key is
the processor name. The processor then needs no quarantine container.

### Create a record yourself

The processor creates its own records. If you pass one of yours to `CosmosChangeFeedQuarantineStore`, set `Document` and
leave out `DocumentHash`. The store computes the hash from the document as you give it, and saves both. You can then
store the same record again, and the first one is kept.

```csharp
var store = new CosmosChangeFeedQuarantineStore(client.GetContainer("shop", "orders-quarantine"));
var now = DateTimeOffset.UtcNow;

var record = new QuarantinedChangeFeedItem
{
    Id = QuarantinedChangeFeedItem.CreateId("orders-search", source),
    Partition = source.Partition,
    Processor = "orders-search",
    ProcessorVersion = "1",
    Source = source, // From ChangeFeedItemProvenance.TryRead
    Reason = "The order has no total.",
    FirstFailure = now,
    LastFailure = now,
    Quarantined = now,
    Attempts = [],
    Document = document,
};

await store.QuarantineAsync(record, cancellationToken);
```

To leave out the document, for example because it is too large, store a copy without it. The copy has the document's hash,
and the store accepts it even if an earlier record has the document:

```csharp
await store.QuarantineAsync(record.WithoutDocument(), cancellationToken);
```

In F#:

```fsharp
let record =
    QuarantinedChangeFeedItem(
        Id = QuarantinedChangeFeedItem.CreateId("orders-search", source),
        Partition = source.Partition,
        Processor = "orders-search",
        ProcessorVersion = "1",
        Source = source,
        Reason = "The order has no total.",
        FirstFailure = now,
        LastFailure = now,
        Quarantined = now,
        Attempts = [||],
        Document = document
    )

task { do! store.QuarantineAsync(record.WithoutDocument(), cancellationToken) }
```

If you have only the hash of the document, set `DocumentTruncated` and `DocumentHash`. `ComputeDocumentHash` computes it
from the document as it was delivered. White space and escapes change the hash, and Cosmos does not keep them. So if an
earlier record has the document, the store may be unable to check it against the hash alone, and then refuses the new
record.

Up to version 0.27.0, the store saved some records that it then refused when they arrived again. Now it throws an
`ArgumentException` and writes nothing. Change a record that it refuses as follows:

| Record | Change |
| --- | --- |
| No document, and `DocumentTruncated` is not set | Set `Document`, and call `WithoutDocument` to leave it out |
| No document and no valid `DocumentHash` | Call `WithoutDocument` on a record that has the document |
| A document, and `DocumentTruncated` is set | Remove one of them |
| A `DocumentHash` of other text, such as the document before you edited it | Leave out `DocumentHash`, or leave out the document |
| A document that is JSON `null` or undefined | Call `WithoutDocument` |
| An `Id` that the SDK cannot read back, such as one with `/`, `%20` or a space at the end | Use `CreateId` |

A record that is already stored with its document but no hash is accepted if its document matches. One that is stored
with neither does not show which document it is of, so the store throws an `InvalidOperationException` when the item
arrives again. Delete that record, then store a new one.

## Leases, names and start positions

- **Processor name.** It is the start of each lease's ID, so it identifies the position in the feed. A processor with a
  new name starts again. The name cannot contain `/`, `\`, `?`, `#`, `%` or `'`. Only the registration sets it. If other
  configuration changes `ProcessorName` later and the processor is enabled, [the host does not
  start](#remove-a-later-processor-name).
- **Endpoint.** The lease ID also contains the host name of the client's endpoint. Use the account's
  global endpoint, and choose a region with `ApplicationRegion` or `ApplicationPreferredRegions`.
- **Instance name.** Instances with the same processor name share the work, and each needs an `InstanceName` of its own.
  The default is the machine name and process ID, such as `web-1/4711`. Set it yourself if two containers can have the
  same host name. If an instance stops without releasing its leases, others take them after about a minute.
- **Start position.** A lease has no saved position until a batch succeeds. Until then, it starts at the
  beginning with `StartFromBeginning`, at `StartTime`, or otherwise with changes made from now on. After
  that, the setting has no effect.
- **Restart before the first success.** Without `StartFromBeginning` or `StartTime`, "now" is when the
  instance itself started. If it restarts before a batch has succeeded, it misses the changes made before
  the restart, including the items of a batch that failed.
- **Shared development containers.** With `IsolateProcessorNamePerMachine`, the processor name includes
  the machine name in the `Development` environment, so each developer receives the whole feed.

### Remove a later processor name

Up to version 0.27.0, a `Configure` or `PostConfigure` that ran after the registration could change `ProcessorName`. The
processor then saved its position under that name. Now the host throws an `OptionsValidationException` when it starts.
If you only remove the setting, the processor uses the leases of its registered name. It then starts from its start
position if there are none, and can skip the changes made while it was stopped.

Suppose that you registered `orders-search`, and a later setting changed the name to `orders-v1`. To keep the saved
position, do this before you start the new version:

1. Register the processor as `orders-v1`.
2. Change the key of its `IChangeFeedQuarantineStore` and `IChangeFeedFailureClassifier`, if it has its own, the name in
   `Configure<ChangeFeedHostOptions>` and the processor name in `AddCosmosChangeFeedContainers` to `orders-v1`.
3. Remove the setting that changed `ProcessorName`.

If another processor is already registered as `orders-v1`, the two have shared its leases, and each has received only
part of the feed. Both need the items that they missed. `StartFromBeginning` and `StartTime` have no effect on a name
that has a saved position, so give each processor a name that has never had leases:

1. Remove the setting that changed `ProcessorName`.
2. Register each processor with a new name, such as `orders-search-2` and `orders-v2`, and change its services, options
   and health check to match, as above. `orders-search` can keep its name if it has never had leases.
3. Set `StartFromBeginning`, or set `StartTime` to a time before the two began to share leases.

Each processor then receives every item from that position again, including those that it has already processed. An item
that was quarantined before can get a second record, because the ID of a record depends on the processor name.

## Permissions

With Microsoft Entra ID, the client's identity needs the
[permissions for the source and lease containers](https://learn.microsoft.com/azure/cosmos-db/change-feed-processor#role-based-access-requirements).
It also needs `items/create` and `items/read` on the quarantine container. The health check reads the
metadata of all three containers, checks their partition key paths and tries to read an item in the
quarantine container. It does not check that the identity can write. Cosmos limits how often an
account's metadata can be read, so do not run the check every few seconds.

## Metrics

Collect the meter `Axiotypic.Cosmos.ChangeFeed`. Each instrument has a `processor` tag, and its name
starts with `cosmos.change_feed.`:

| Instrument | Type | Measures |
| --- | --- | --- |
| `items.processed` | Counter | Items processed |
| `items.retries` | Counter | Failed attempts that were retried |
| `items.quarantined` | Counter | Items quarantined, with a `reason` tag of `permanent` or `malformed` |
| `batches.processed` | Counter | Batches with every item processed or quarantined |
| `batches.failed` | Counter | Batches that will be delivered again |
| `last_processed_age` | Gauge, in seconds | Time since the newest processed item was written |
| `estimated_pending_items` | Gauge | Items still to read, from the SDK's estimator, which counts 1 for each lease with no saved position |

`last_processed_age` also grows when nothing changes in the source container. Compare it with
`estimated_pending_items` to tell a quiet feed from a stalled one.

Change the names for every processor in the host with `ChangeFeedMetricsOptions`:

```csharp
builder.Services.Configure<ChangeFeedMetricsOptions>(options =>
{
    options.MeterName = "Shop.Feeds";
    options.InstrumentPrefix = "shop.feeds"; // shop.feeds.items.processed
});
```

Logs use the category `Axiotypic.Cosmos.ChangeFeed.ChangeFeedProcessorHost`. They contain item IDs,
exceptions and quarantine reasons.

## Test a processor

`ChangeFeedBatchProcessor` applies the same retries and quarantine to a batch that you give it. Use it to test an item
processor without a host or a Cosmos account. You supply the quarantine store, so that the test can see which items were
quarantined:

```csharp
using System.Text.Json;
using Axiotypic.Cosmos.ChangeFeed;

var quarantine = new ListQuarantineStore();
var options = new ChangeFeedHostOptions { MaxAttempts = 3, RetryDelay = TimeSpan.Zero };
var batch = new ChangeFeedBatchProcessor("orders", options, quarantine);
var processor = new OrderProcessor();

// The first item succeeds. The second fails permanently, so it is quarantined.
await batch.ProcessBatchAsync(
    processor,
    "0",
    [JsonElement.Parse("""{ "id": "order-1", "total": 5 }"""), JsonElement.Parse("""{ "id": "order-2" }""")],
    CancellationToken.None);

Console.WriteLine(quarantine.Records[0].Source.Id); // order-2
Console.WriteLine(quarantine.Records[0].Reason); // The order has no total.

// This item fails transiently on each of its three attempts, so the batch fails.
try
{
    await batch.ProcessBatchAsync(
        processor, "0", [JsonElement.Parse("""{ "id": "order-3", "total": -1 }""")], CancellationToken.None);
}
catch (ChangeFeedBatchFailedException exception)
{
    Console.WriteLine(exception.InnerException?.Message); // The service is busy.
}

public sealed class OrderProcessor : IChangeFeedItemProcessor
{
    public ValueTask ProcessAsync(ChangeFeedItem item, CancellationToken cancellationToken)
    {
        if (!item.Document.TryGetProperty("total", out var total))
        {
            throw ChangeFeedItemException.Permanent("The order has no total.");
        }

        // A negative total stands in for a service that cannot be reached.
        return total.GetDecimal() < 0 ? throw new TimeoutException("The service is busy.") : ValueTask.CompletedTask;
    }
}

public sealed class ListQuarantineStore : IChangeFeedQuarantineStore
{
    public List<QuarantinedChangeFeedItem> Records { get; } = [];

    public ValueTask QuarantineAsync(QuarantinedChangeFeedItem item, CancellationToken cancellationToken)
    {
        Records.Add(item);
        return ValueTask.CompletedTask;
    }
}
```

In F#, the constructor and the call are:

```fsharp
let options = ChangeFeedHostOptions(MaxAttempts = 3, RetryDelay = TimeSpan.Zero)
let batch = ChangeFeedBatchProcessor("orders", options, quarantine)

task { do! batch.ProcessBatchAsync(processor, "0", documents, cancellationToken) }
```

This constructor uses `ChangeFeedFailureClassifier.Default` and the system clock, and records no metrics or logs. To
supply your own classifier, metrics, clock or logger, use the constructor that takes all four.

Both constructors throw an `ArgumentException` if the retry or quarantine settings are outside the limits that a host
allows. For a single attempt, set `MaxAttempts` to 1. To retry without a delay, set `RetryDelay` to zero. The other
settings can keep their defaults. The options are not copied, so a change to them applies from the next batch.

To make a `ChangeFeedItem` from raw JSON, first read where the document came from with
`ChangeFeedItemProvenance.TryRead`. It returns `false` for a document without a usable `id`, which the processor
would quarantine. It throws `ArgumentNullException` if the database, container or path is `null`.

```csharp
if (ChangeFeedItemProvenance.TryRead(document, "shop", "orders", "/partition", "0", out var source))
{
    await indexer.ProcessAsync(new ChangeFeedItem(document, source), cancellationToken);
}
```

Without the last argument, `TryRead` returns the provenance or `null`. That form suits F#. With nullness checks on, its
compiler makes you handle `null`, but it does not learn from the Boolean result that `source` is present.

```fsharp
match ChangeFeedItemProvenance.TryRead(document, "shop", "orders", "/partition", "0") with
| null -> printfn "The document has no usable id."
| source -> printfn $"Read {source.Id}."
```

To use the Boolean form in F#, give the variable its type and pass it with `&`:

```fsharp
let mutable source = Unchecked.defaultof<ChangeFeedItemProvenance>

if ChangeFeedItemProvenance.TryRead(document, "shop", "orders", "/partition", "0", &source) then
    printfn $"Read {source.Id}."
```
