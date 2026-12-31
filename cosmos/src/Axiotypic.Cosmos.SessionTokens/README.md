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

Save two values from each response to a request for items: the token, and the ID of the container that it came from. The
token has every range that the client has seen, together with the ranges that the request carried. If a response has no
token, for example because Cosmos limited the rate of requests, keep the values that you have.

```csharp
var response = await container.CreateItemAsync(order, new PartitionKey(order.Id));

var token = response.Headers.Session;
var owner = response.Headers.GetSessionTokenOwner();
```

Set both on the next request, in this process or another:

```csharp
var options = new ItemRequestOptions { SessionToken = token };
options.SetSessionTokenOwner(owner);

var order = await container.ReadItemAsync<Order>(id, new PartitionKey(id), options);
```

```fsharp
let options = ItemRequestOptions(SessionToken = token)
options.SetSessionTokenOwner owner

let! order = container.ReadItemAsync<Order>(id, PartitionKey id, options)
```

**Always set the owner.** Once the client has seen the container's ID, it ignores a token that has another ID or none,
and the SDK uses its own session for that request. If a container is deleted and created again with the same name, a
token from the old one can ask for writes that the new one does not have. Only the ID tells the two apart.

If requests of one user run at the same time, their responses can arrive in any order. To combine two tokens that have
the same owner, use `CosmosSessionTokens.TryMerge`. If the owners differ, keep the token and owner of the latest
response.

```csharp
if (CosmosSessionTokens.TryMerge(saved, token, out var merged))
{
    saved = merged;
}
```

If you use the same options for several requests, update them after each response:

```csharp
options.SessionToken = options.MergeSessionToken(options.SessionToken, response.Headers);
```

## Protect the token

A token contains no data from your items, but it changes how a read behaves. A client that can edit its token can ask
for a write that does not exist, which makes the SDK retry and then fail, or can lower its own minimum. Sign or
encrypt a token that passes through a browser, and limit its length. A carried token never changes what the client
has recorded for other requests.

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
