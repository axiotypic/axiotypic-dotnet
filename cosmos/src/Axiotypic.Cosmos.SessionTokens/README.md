# Axiotypic.Cosmos.SessionTokens

Carry Azure Cosmos DB session tokens between processes, so that a user can read what they just wrote whichever
server answers. The library merges a carried token with what the client has already seen.

## Why merge

With session consistency, a session token says how far a reader has got in each partition key range of a container.
The Cosmos SDK keeps the token of each client for you. If another server can answer the next request, the
application has to carry the token itself, for example in a cookie. Microsoft explains this in
[Utilize session tokens](https://learn.microsoft.com/azure/cosmos-db/how-to-manage-consistency#utilize-session-tokens).

When a request has a token of its own, the SDK uses it instead of the client's session. If the token is older, or
has no entry for the range, a read can return data older than this client has already seen. The library adds the
client's own progress to the token first. For example, a client has seen write 100 in range 0:

| The request carries | The SDK alone uses | With this library |
| --- | --- | --- |
| No token | The client's session | The client's session |
| `1:-1#5` | `1:-1#5`, which has no minimum for range 0 | `0:-1#100,1:-1#5` |
| `0:-1#90` | `0:-1#90` | `0:-1#100` |

## Set up a client

Add the handler to the options before you create the client. Each client needs options of its own.

```csharp
using Axiotypic.Cosmos.SessionTokens;
using Microsoft.Azure.Cosmos;

var options = new CosmosClientOptions().AddSessionTokenMerging();
var client = new CosmosClient(endpoint, credential, options);
```

```fsharp
open Axiotypic.Cosmos.SessionTokens
open Microsoft.Azure.Cosmos

let options = CosmosClientOptions().AddSessionTokenMerging()
let client = new CosmosClient(endpoint, credential, options)
```

With a `CosmosClientBuilder`, call `AddCustomHandlers(new CosmosSessionTokenHandler())`.

## Carry a token

A token does not say which container it came from. Only the container's ID does, which this library calls the owner.
`CosmosSessionProgress` takes both from the same response and holds them together in a value that cannot change. Capture
it from the response to a request for items:

```csharp
var response = await container.CreateItemAsync(order, new PartitionKey(order.Id));

var progress = CosmosSessionProgress.FromHeaders(response.Headers);
```

Save `progress.Token` and `progress.OwnerId`. Restore them for the next request, in this process or another:

```csharp
var progress = new CosmosSessionProgress(token, ownerId);
var options = new ItemRequestOptions();
options.SetSessionProgress(progress);

var response = await container.ReadItemAsync<Order>(id, new PartitionKey(id), options);
progress = progress.Advance(response.Headers);
```

```fsharp
let progress = CosmosSessionProgress(token, ownerId)
let options = ItemRequestOptions()
options.SetSessionProgress progress

let! response = container.ReadItemAsync<Order>(id, PartitionKey id, options)
let next = progress.Advance response.Headers
```

`SetSessionProgress` also takes the `QueryRequestOptions` of a query. It replaces the token and the owner, and leaves
your other properties alone.

System.Text.Json can write and read the value, if you prefer that to two strings. The names are always `Token` and
`OwnerId`, so the process that reads can have other naming settings than the one that wrote:

```csharp
var json = JsonSerializer.Serialize(progress, JsonSerializerOptions.Web);

// In another process.
var progress = JsonSerializer.Deserialize<CosmosSessionProgress>(json);
```

```fsharp
let json = JsonSerializer.Serialize(progress, JsonSerializerOptions.Web)

// In another process.
let progress = JsonSerializer.Deserialize<CosmosSessionProgress> json
```

Other serializers can use other names. If the names do not match, you get a value with no progress, and no error.

If you use source generation and set `PreferredObjectCreationHandling` to `Populate`, System.Text.Json does not change a
property that holds the value, and gives no error. Put `[JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]`
on that property. Without source generation, you do not need the attribute.

### Capture or advance

`FromHeaders` gives you only what one response says. `Advance` adds a response to what you already have, and returns a new
value. Use `Advance` if you have earlier progress, because a response can have no token, for example when Cosmos limited
the rate of requests.

| The response has | `Advance` returns |
| --- | --- |
| The same owner, or none, and a token | Both tokens merged, or the response's token if they cannot be merged |
| The same owner, or none, and no token | The progress that you had |
| An owner, and yours is different or not known | The response's token and owner, even if it has no token |

### Missing values

An empty string counts as null. Both parts can be null:

- **Neither.** `default(CosmosSessionProgress)`, or `CosmosSessionProgress()` in F#, means that nothing has been seen. The
  SDK uses its own session for the request. Start from it if you have no saved progress.
- **A token with no owner.** Cosmos sends this when an item is not found. Once the client has seen the container's ID, it
  ignores the token, and the SDK uses its own session.
- **An owner with no token.** You know which container answered, but not how far it had got. The SDK uses its own session.

### Recreated containers

If a container is deleted and created again with the same name, a token from the old one can ask for writes that the new
one does not have. A client ignores a token from another owner only if it has seen the new container's ID, or the deletion.
Before that, it sends the old token.

`Advance` drops the old progress when a response has the new ID. A response with no ID, such as one for an item that is
not found, does not show that the container changed, so `Advance` keeps the old owner. If your application knows that the
container was deleted, discard the saved progress and start again from the default value.

### Use the two strings

You can carry the two strings yourself. Other types of options, such as `TransactionalBatchRequestOptions`, need this.
**Always set the owner** with the token.

```csharp
var token = response.Headers.Session;
var owner = response.Headers.GetSessionTokenOwner();

var options = new ItemRequestOptions { SessionToken = token };
options.SetSessionTokenOwner(owner);
```

```fsharp
let token = response.Headers.Session
let owner = response.Headers.GetSessionTokenOwner()

let options = ItemRequestOptions(SessionToken = token)
options.SetSessionTokenOwner owner
```

If requests of one user run at the same time on different servers, you can have two saved tokens. To combine two that
have the same owner, use `CosmosSessionTokens.TryMerge`. If only one has an owner, keep that token and its owner, because
clients can ignore the other. If the owners differ, or neither is known, keep the token and owner of the latest response.

```csharp
if (CosmosSessionTokens.TryMerge(saved, token, out var merged))
{
    saved = merged;
}
```

If you use the same options for several requests, update them after each response. This follows the same rules as
`Advance`, and changes the owner in the options:

```csharp
options.SessionToken = options.MergeSessionToken(options.SessionToken, response.Headers);
```

## Protect the token

A token contains no data from your items, but it changes how a read behaves. A client that can edit its token can ask
for a write that does not exist, which makes the SDK retry and then fail, or can lower its own minimum. Sign or
encrypt a token that passes through a browser, and limit its length. A carried token never changes what the client
has recorded for other requests.

`CosmosSessionProgress.ToString()` says only whether the token and the owner are present, so a log message that includes
the value does not repeat the token. A serializer, or a logger that records each property, still writes both.

A token grows with the number of ranges that the client has seen, and keeps the entries of ranges that have since been
split. Check that it fits where you put it. Browsers limit a cookie to about 4 KB.

## Limits

- **Bulk execution.** The SDK refuses a session token, or an owner, on an operation of a client with
  `AllowBulkExecution`. To use the same options again, set `SessionToken` to null and call `SetSessionTokenOwner(null)`.
  This is enough only if `Properties` is then null, because the SDK refuses any other properties too, even an empty
  dictionary. If you need to keep other properties, use new options for the bulk operation.
- **Strong consistency between regions.** Merging does not add it. A process that has no token for a write can still
  read an older version.
- **Unknown formats.** If a carried token cannot be read, the SDK uses its own session for that request. If a response
  has a token that cannot be read, or whose entries conflict, the client ignores carried tokens for that container until
  it is created again. Reads still keep to what this client has seen, but not to what another process wrote.
- **Responses without a container ID.** Cosmos sends a token but no ID when an item is not found. Once the client has
  seen the ID, it counts these responses for that container. Before that, they may be from an older container with the
  same name. The client then ignores carried tokens until its progress in the known container has caught up in the
  same ranges.
- **New SDK versions.** The library uses the SDK's public API, but the format of a token is not documented. The
  tests compare the merge rules and the header names with the SDK's own, at the version that this package depends on.
  NuGet lets you use a later version, which these tests have not covered.
- **The SDK's merge setting.** The rules are the SDK's defaults. They do not follow the environment variable
  `AZURE_COSMOS_SESSION_TOKEN_FALSE_PROGRESS_MERGE_DISABLED`, which changes how the SDK merges tokens after the
  regions of an account change.
- **Deleted containers.** The client remembers the last 1,000 containers that it deleted, so that it can recognize their
  tokens. A token from an earlier one is accepted until the client sees the ID of the container that replaced it.
- **Testing.** The tests run the SDK in gateway mode against simulated responses. They do not use a live account, direct
  mode or an account with several regions.
